extern alias AuthService;
extern alias ClaimService;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Http;
using AuthServiceProgram = AuthService::Program;
using ClaimService::SekaiPlatform.ClaimService.Claiming;
using ClaimServiceProgram = ClaimService::Program;

namespace SekaiPlatform.IntegrationTests;

/// <summary>
/// Verifies claiming data model constraints, task read/write endpoints, and API proxy wiring.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public sealed class ClaimingIntegrationTests
{
    private const string ClaimTaskRoleStatusNotOpen = "not_open";
    private const string ClaimTaskRoleStatusAssigned = "assigned";
    private const string ClaimTaskRoleStatusTaskCancelled = "task_cancelled";

    private readonly IntegrationTestDatabaseFixture fixture;

    /// <summary>
    /// Creates tests backed by the shared migrated integration database.
    /// </summary>
    public ClaimingIntegrationTests(IntegrationTestDatabaseFixture fixture)
    {
        this.fixture = fixture;
    }

    /// <summary>
    /// Ensures claiming rows can be inserted while invalid assignments are rejected by PostgreSQL.
    /// </summary>
    [Fact]
    public async Task ClaimingTables_AllowBaselineRowsAndRejectDuplicateActiveAssignment()
    {
        await using var dbContext = fixture.CreateDbContext();
        var tenant = await dbContext.Tenants.SingleAsync(item => item.Name == IntegrationTestDatabaseFixture.TenantName);
        var user = await dbContext.Users.SingleAsync(item => item.QqId == IntegrationTestDatabaseFixture.NormalUserQqId);
        var otherUser = await dbContext.Users.SingleAsync(item => item.QqId == IntegrationTestDatabaseFixture.TenantAdminQqId);
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N");

        var task = new ClaimTask
        {
            TenantId = tenant.Id,
            Title = $"抢活骨架任务 {suffix}",
            Description = "claiming schema test",
            WordCount = 1200,
            DeadlineAt = now.AddDays(1),
            UnlockAt = now.AddMinutes(-1),
            Status = ClaimTaskStatuses.Published,
            IsDemo = false,
            CreatedBy = user.Id,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTasks.Add(task);
        await dbContext.SaveChangesAsync();

        var role = new ClaimTaskRole
        {
            TenantId = tenant.Id,
            TaskId = task.Id,
            RoleKey = ClaimRoleKeys.Timing,
            RoleLabel = "时轴",
            SortOrder = 3,
            CreatedAt = now,
            UpdatedAt = now
        };
        var secondaryRole = new ClaimTaskRole
        {
            TenantId = tenant.Id,
            TaskId = task.Id,
            RoleKey = ClaimRoleKeys.Proofreading,
            RoleLabel = "校对",
            SortOrder = 2,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTaskRoles.AddRange(role, secondaryRole);
        await dbContext.SaveChangesAsync();

        var attempt = CreateSucceededAttempt(tenant.Id, task.Id, user.Id, role.Id, now, 1);
        dbContext.ClaimAttempts.Add(attempt);
        await dbContext.SaveChangesAsync();

        dbContext.ClaimAttemptChoices.Add(new ClaimAttemptChoice
        {
            TenantId = tenant.Id,
            AttemptId = attempt.Id,
            TaskId = task.Id,
            TaskRoleId = role.Id,
            PreferenceOrder = 1,
            Result = ClaimAttemptChoiceResults.Assigned,
            CreatedAt = now
        });
        dbContext.ClaimAssignments.Add(new ClaimAssignment
        {
            TenantId = tenant.Id,
            TaskId = task.Id,
            TaskRoleId = role.Id,
            UserId = user.Id,
            AttemptId = attempt.Id,
            AssignedAt = now,
            Status = ClaimAssignmentStatuses.Active,
            CreatedAt = now,
            UpdatedAt = now
        });
        await dbContext.SaveChangesAsync();

        await using (var duplicateContext = fixture.CreateDbContext())
        {
            var duplicateAttempt = CreateSucceededAttempt(tenant.Id, task.Id, user.Id, role.Id, now, 2);
            duplicateContext.ClaimAttempts.Add(duplicateAttempt);
            await duplicateContext.SaveChangesAsync();
            duplicateContext.ClaimAssignments.Add(new ClaimAssignment
            {
                TenantId = tenant.Id,
                TaskId = task.Id,
                TaskRoleId = role.Id,
                UserId = user.Id,
                AttemptId = duplicateAttempt.Id,
                AssignedAt = now.AddSeconds(1),
                Status = ClaimAssignmentStatuses.Active,
                CreatedAt = now.AddSeconds(1),
                UpdatedAt = now.AddSeconds(1)
            });

            await Assert.ThrowsAsync<DbUpdateException>(() => duplicateContext.SaveChangesAsync());
        }

        await using var mismatchedUserContext = fixture.CreateDbContext();
        var mismatchedAttempt = CreateSucceededAttempt(tenant.Id, task.Id, user.Id, secondaryRole.Id, now, 3);
        mismatchedUserContext.ClaimAttempts.Add(mismatchedAttempt);
        await mismatchedUserContext.SaveChangesAsync();
        mismatchedUserContext.ClaimAssignments.Add(new ClaimAssignment
        {
            TenantId = tenant.Id,
            TaskId = task.Id,
            TaskRoleId = secondaryRole.Id,
            UserId = otherUser.Id,
            AttemptId = mismatchedAttempt.Id,
            AssignedAt = now.AddSeconds(2),
            Status = ClaimAssignmentStatuses.Active,
            CreatedAt = now.AddSeconds(2),
            UpdatedAt = now.AddSeconds(2)
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => mismatchedUserContext.SaveChangesAsync());
    }

    /// <summary>
    /// Verifies Claim Service internal endpoints enforce token actor/scope and validate claim submissions.
    /// </summary>
    [Fact]
    public async Task ClaimServiceInternalEndpoints_RequireInternalTokenAndValidateClaimSubmissions()
    {
        var userContext = await GetNormalUserContextAsync();
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var missingToken = await client.GetAsync("/internal/claiming/server-time");
        Assert.Equal(HttpStatusCode.Unauthorized, missingToken.StatusCode);

        using var wrongScopeRequest = new HttpRequestMessage(HttpMethod.Get, "/internal/claiming/server-time");
        wrongScopeRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            IntegrationTestInternalAuth.Issue(
                SekaiInternalAuthDefaults.ApiServiceActor,
                SekaiInternalAuthDefaults.ClaimServiceActor,
                SekaiInternalAuthDefaults.SearchQueryScope,
                userContext.UserId,
                userContext.TenantId));
        using var wrongScope = await client.SendAsync(wrongScopeRequest);
        Assert.Equal(HttpStatusCode.Forbidden, wrongScope.StatusCode);

        using var invalidSubjectRequest = new HttpRequestMessage(HttpMethod.Get, "/internal/claiming/server-time");
        invalidSubjectRequest.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            IntegrationTestInternalAuth.IssueWithRawDelegation(
                SekaiInternalAuthDefaults.ApiServiceActor,
                SekaiInternalAuthDefaults.ClaimServiceActor,
                SekaiInternalAuthDefaults.ClaimTasksReadScope,
                "not-a-number",
                userContext.TenantId.ToString(),
                userContext.UserId.ToString()));
        using var invalidSubject = await client.SendAsync(invalidSubjectRequest);
        Assert.Equal(HttpStatusCode.Forbidden, invalidSubject.StatusCode);

        using var serverTime = await SendClaimInternalAsync(
            client,
            "/internal/claiming/server-time",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            userContext);
        Assert.Equal(HttpStatusCode.OK, serverTime.StatusCode);
        var serverTimeJson = await ReadJsonAsync(serverTime);
        Assert.True(serverTimeJson.RootElement.TryGetProperty("server_time", out _));

        using var captcha = await SendClaimInternalAsync(
            client,
            "/internal/claiming/captcha/config",
            SekaiInternalAuthDefaults.ClaimCaptchaConfigReadScope,
            userContext);
        Assert.Equal(HttpStatusCode.OK, captcha.StatusCode);
        var captchaJson = await ReadJsonAsync(captcha);
        Assert.Equal("aliyun", captchaJson.RootElement.GetProperty("provider").GetString());
        Assert.Equal("cn", captchaJson.RootElement.GetProperty("region").GetString());
        Assert.Equal("test-captcha-prefix", captchaJson.RootElement.GetProperty("prefix").GetString());
        Assert.Equal(JsonValueKind.Null, captchaJson.RootElement.GetProperty("encrypted_scene_id").ValueKind);
        Assert.Equal(JsonValueKind.Null, captchaJson.RootElement.GetProperty("encrypted_scene_id_expires_at").ValueKind);

        using var tasks = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            userContext);
        Assert.Equal(HttpStatusCode.OK, tasks.StatusCode);
        var tasksJson = await ReadJsonAsync(tasks);
        Assert.True(tasksJson.RootElement.TryGetProperty("items", out _));

        using var claim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            "/internal/claiming/tasks/1/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            userContext,
            new { });
        Assert.Equal(HttpStatusCode.BadRequest, claim.StatusCode);
        await AssertStandardErrorAsync(claim);
    }

    /// <summary>
    /// Verifies API Service claiming proxies require tenant context, pre-check admin role, and issue claim scopes.
    /// </summary>
    [Fact]
    public async Task ApiClaimingProxy_ForwardsClaimScopesAndPreventsUnauthorizedAdminForwarding()
    {
        using var claimHandler = new FakeClaimServiceHandler();
        await using var authFactory = new AuthServiceFactory(fixture.ConnectionString);
        await using var apiFactory = new ApiServiceFactory(fixture.ConnectionString, authFactory, claimHandler);
        using var client = apiFactory.CreateClient();

        var login = await LoginAsync(
            client,
            IntegrationTestDatabaseFixture.NormalUserQqId,
            IntegrationTestDatabaseFixture.NormalUserPassword);

        using var serverTime = await SendWithBearerAsync(
            client,
            HttpMethod.Get,
            "/api/claiming/server-time",
            login.Token,
            forwardedFor: "198.51.100.10");
        Assert.Equal(HttpStatusCode.OK, serverTime.StatusCode);
        var normalRequest = Assert.Single(claimHandler.Requests);
        Assert.Equal("/internal/claiming/server-time", normalRequest.Path);
        Assert.Equal("198.51.100.10", normalRequest.ClientIp);
        AssertClaimToken(
            normalRequest.Token,
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            login.UserId,
            login.TenantId);

        using var taskList = await SendWithBearerAsync(
            client,
            HttpMethod.Get,
            "/api/claiming/tasks?include_demo=true",
            login.Token);
        Assert.Equal(HttpStatusCode.OK, taskList.StatusCode);
        var taskListRequest = claimHandler.Requests.Last();
        Assert.Equal("/internal/claiming/tasks", taskListRequest.Path);
        Assert.Equal("?include_demo=true", taskListRequest.Query);
        AssertClaimToken(
            taskListRequest.Token,
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            login.UserId,
            login.TenantId);

        using var normalAdmin = await SendWithBearerAsync(
            client,
            HttpMethod.Post,
            "/api/claiming/admin/tasks",
            login.Token,
            "{}");
        Assert.Equal(HttpStatusCode.Forbidden, normalAdmin.StatusCode);
        Assert.Equal(2, claimHandler.Requests.Count);

        var adminLogin = await LoginAsync(
            client,
            IntegrationTestDatabaseFixture.TenantAdminQqId,
            IntegrationTestDatabaseFixture.TenantAdminPassword);
        using var adminAudit = await SendWithBearerAsync(
            client,
            HttpMethod.Get,
            "/api/claiming/admin/attempts?result=succeeded",
            adminLogin.Token);
        Assert.Equal(HttpStatusCode.OK, adminAudit.StatusCode);
        Assert.Equal(
            "/internal/claiming/admin/attempts",
            claimHandler.Requests.Last().Path);
        AssertClaimToken(
            claimHandler.Requests.Last().Token,
            SekaiInternalAuthDefaults.ClaimAttemptsAuditReadScope,
            adminLogin.UserId,
            adminLogin.TenantId);

        using var claimSubmit = await SendWithBearerAsync(
            client,
            HttpMethod.Post,
            "/api/claiming/tasks/123/claim",
            adminLogin.Token,
            """{"captcha_verify_param":"m4-stub-token","role_choices":[{"task_role_id":456,"preference_order":1}]}""",
            forwardedFor: "198.51.100.20");
        Assert.Equal(HttpStatusCode.Accepted, claimSubmit.StatusCode);
        var claimSubmitRequest = claimHandler.Requests.Last();
        Assert.Equal("/internal/claiming/tasks/123/claim", claimSubmitRequest.Path);
        Assert.Equal("198.51.100.20", claimSubmitRequest.ClientIp);
        Assert.False(string.IsNullOrWhiteSpace(claimSubmitRequest.ReceivedAt));
        AssertClaimToken(
            claimSubmitRequest.Token,
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            adminLogin.UserId,
            adminLogin.TenantId);

        var noTenantLogin = await LoginWithoutTenantAsync(
            client,
            IntegrationTestDatabaseFixture.MultiTenantUserQqId,
            IntegrationTestDatabaseFixture.MultiTenantUserPassword);
        using var noTenant = await SendWithBearerAsync(
            client,
            HttpMethod.Get,
            "/api/claiming/server-time",
            noTenantLogin.Token);
        Assert.Equal(HttpStatusCode.Forbidden, noTenant.StatusCode);
        Assert.Equal(4, claimHandler.Requests.Count);
    }

    /// <summary>
    /// Verifies Claim Service task administration lifecycle and visibility rules for Milestone 3.
    /// </summary>
    [Fact]
    public async Task ClaimServiceTaskAdminEndpoints_CreateUpdatePublishAndCancelTasks()
    {
        var adminContext = await GetTenantAdminUserContextAsync();
        var normalContext = await GetNormalUserContextAsync();
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();
        var now = DateTimeOffset.UtcNow;
        var title = $"Milestone 3 抢活任务 {Guid.NewGuid():N}";

        using var normalCreate = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            "/internal/claiming/admin/tasks",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            normalContext,
            new
            {
                title = $"{title} 普通成员禁止创建",
                unlock_at = now.AddHours(1),
                role_keys = new[] { ClaimRoleKeys.Timing }
            });
        Assert.Equal(HttpStatusCode.Forbidden, normalCreate.StatusCode);

        using var create = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            "/internal/claiming/admin/tasks",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext,
            new
            {
                title,
                description = "初始说明",
                word_count = 1200,
                deadline_at = now.AddDays(1),
                unlock_at = now.AddHours(1),
                role_keys = new[] { ClaimRoleKeys.Timing, ClaimRoleKeys.Proofreading }
            });
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        var createdJson = await ReadJsonAsync(create);
        var taskId = createdJson.RootElement.GetProperty("task_id").GetInt64();
        Assert.Equal(ClaimTaskStatuses.Draft, createdJson.RootElement.GetProperty("status").GetString());
        Assert.False(createdJson.RootElement.GetProperty("is_demo").GetBoolean());
        Assert.Equal(
            [ClaimRoleKeys.Proofreading, ClaimRoleKeys.Timing],
            createdJson.RootElement.GetProperty("roles")
                .EnumerateArray()
                .Select(role => role.GetProperty("role_key").GetString()!)
                .ToArray());
        Assert.All(createdJson.RootElement.GetProperty("roles").EnumerateArray(), role =>
        {
            Assert.Equal(ClaimTaskRoleStatusNotOpen, role.GetProperty("status").GetString());
        });

        using var normalDraftList = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, normalDraftList.StatusCode);
        AssertTaskListDoesNotContain(await ReadJsonAsync(normalDraftList), taskId);

        using var adminDraftList = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?status=draft",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            adminContext);
        Assert.Equal(HttpStatusCode.OK, adminDraftList.StatusCode);
        AssertTaskListContains(await ReadJsonAsync(adminDraftList), taskId);

        using var duplicateRolePatch = await SendClaimInternalAsync(
            client,
            HttpMethod.Patch,
            $"/internal/claiming/admin/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext,
            new { role_keys = new[] { ClaimRoleKeys.Timing, ClaimRoleKeys.Timing } });
        Assert.Equal(HttpStatusCode.BadRequest, duplicateRolePatch.StatusCode);
        await AssertStandardErrorAsync(duplicateRolePatch);

        using var emptyRolePatch = await SendClaimInternalAsync(
            client,
            HttpMethod.Patch,
            $"/internal/claiming/admin/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext,
            new { role_keys = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.BadRequest, emptyRolePatch.StatusCode);

        using var patch = await SendClaimInternalAsync(
            client,
            HttpMethod.Patch,
            $"/internal/claiming/admin/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext,
            new
            {
                title = $"{title} Updated",
                description = (string?)null,
                role_keys = new[] { ClaimRoleKeys.TranslationApproval, ClaimRoleKeys.Typesetting }
            });
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        var patchedJson = await ReadJsonAsync(patch);
        Assert.Equal($"{title} Updated", patchedJson.RootElement.GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, patchedJson.RootElement.GetProperty("description").ValueKind);
        Assert.Equal(
            [ClaimRoleKeys.TranslationApproval, ClaimRoleKeys.Typesetting],
            patchedJson.RootElement.GetProperty("roles")
                .EnumerateArray()
                .Select(role => role.GetProperty("role_key").GetString()!)
                .ToArray());

        using var publish = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/admin/tasks/{taskId}/publish",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext);
        Assert.Equal(HttpStatusCode.OK, publish.StatusCode);
        var publishedJson = await ReadJsonAsync(publish);
        Assert.Equal(ClaimTaskStatuses.Published, publishedJson.RootElement.GetProperty("status").GetString());
        Assert.All(publishedJson.RootElement.GetProperty("roles").EnumerateArray(), role =>
        {
            Assert.Equal(ClaimTaskRoleStatusNotOpen, role.GetProperty("status").GetString());
        });

        using var normalPublishedDetail = await SendClaimInternalAsync(
            client,
            $"/internal/claiming/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, normalPublishedDetail.StatusCode);
        Assert.Equal(taskId, (await ReadJsonAsync(normalPublishedDetail)).RootElement.GetProperty("task_id").GetInt64());

        using var patchPublished = await SendClaimInternalAsync(
            client,
            HttpMethod.Patch,
            $"/internal/claiming/admin/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext,
            new { title = $"{title} Forbidden" });
        Assert.Equal(HttpStatusCode.Conflict, patchPublished.StatusCode);
        await AssertStandardErrorAsync(patchPublished);

        using var cancel = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/admin/tasks/{taskId}/cancel",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext);
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        var cancelledJson = await ReadJsonAsync(cancel);
        Assert.Equal(ClaimTaskStatuses.Cancelled, cancelledJson.RootElement.GetProperty("status").GetString());
        Assert.All(cancelledJson.RootElement.GetProperty("roles").EnumerateArray(), role =>
        {
            Assert.Equal(ClaimTaskRoleStatusTaskCancelled, role.GetProperty("status").GetString());
        });

        using var cancelAgain = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/admin/tasks/{taskId}/cancel",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext);
        Assert.Equal(HttpStatusCode.Conflict, cancelAgain.StatusCode);

        using var normalCancelledDetail = await SendClaimInternalAsync(
            client,
            $"/internal/claiming/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.NotFound, normalCancelledDetail.StatusCode);
    }

    /// <summary>
    /// Verifies Demo provisioning and task query validation stay within Milestone 3 boundaries.
    /// </summary>
    [Fact]
    public async Task ClaimServiceTaskQueries_ValidateParametersAndProvisionDemoOnDemand()
    {
        var (normalContext, adminContext) = await CreateIsolatedTenantContextsAsync();
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();
        var demoCountBefore = await CountActiveDemoTasksAsync(normalContext.TenantId);

        using var includeDemoFalse = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?include_demo=false",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, includeDemoFalse.StatusCode);
        Assert.Equal(demoCountBefore, await CountActiveDemoTasksAsync(normalContext.TenantId));

        using var invalidRole = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?role_key=bad",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.BadRequest, invalidRole.StatusCode);
        await AssertStandardErrorAsync(invalidRole);

        using var invalidPage = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?page=0",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);

        using var excessivePage = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?page=101&page_size=100",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.BadRequest, excessivePage.StatusCode);

        using var invalidCreate = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            "/internal/claiming/admin/tasks",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope,
            adminContext,
            new
            {
                title = "非法职能抢活任务",
                unlock_at = DateTimeOffset.UtcNow.AddHours(1),
                role_keys = new[] { "bad_role" }
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        await AssertStandardErrorAsync(invalidCreate);

        var beforeDemoRead = DateTimeOffset.UtcNow;
        using var includeDemoTrue = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?include_demo=true",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, includeDemoTrue.StatusCode);
        var demoCountAfterFirstRead = await CountActiveDemoTasksAsync(normalContext.TenantId);
        Assert.Equal(demoCountBefore + 1, demoCountAfterFirstRead);
        var demoJson = await ReadJsonAsync(includeDemoTrue);
        var demoTask = demoJson.RootElement.GetProperty("items")
            .EnumerateArray()
            .First(item => item.GetProperty("is_demo").GetBoolean());
        Assert.Equal(ClaimTaskStatuses.Published, demoTask.GetProperty("status").GetString());
        var demoUnlockAt = demoTask.GetProperty("unlock_at").GetDateTimeOffset();
        Assert.True(demoUnlockAt > beforeDemoRead);
        Assert.True(demoUnlockAt <= beforeDemoRead.Add(ClaimDemoMaintenance.RollInterval).AddSeconds(1));
        Assert.Equal(5, demoTask.GetProperty("roles").GetArrayLength());
        Assert.All(demoTask.GetProperty("roles").EnumerateArray(), role =>
        {
            Assert.Equal(JsonValueKind.Null, role.GetProperty("assignment").ValueKind);
        });

        using var includeDemoAgain = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?include_demo=true",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, includeDemoAgain.StatusCode);
        Assert.Equal(demoCountAfterFirstRead, await CountActiveDemoTasksAsync(normalContext.TenantId));

        await using var dbContext = fixture.CreateDbContext();
        var demoTaskIds = await dbContext.ClaimTasks
            .Where(task => task.TenantId == normalContext.TenantId && task.IsDemo)
            .Select(task => task.Id)
            .ToArrayAsync();
        Assert.Empty(await dbContext.ClaimAttempts
            .Where(attempt => demoTaskIds.Contains(attempt.TaskId))
            .ToArrayAsync());
        Assert.Empty(await dbContext.ClaimAssignments
            .Where(assignment => demoTaskIds.Contains(assignment.TaskId))
            .ToArrayAsync());
    }

    /// <summary>
    /// Verifies task lists put the newest unlock time first for the claiming lobby.
    /// </summary>
    [Fact]
    public async Task ClaimServiceTaskQueries_OrderTasksByNewestUnlockTime()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var now = DateTimeOffset.UtcNow;
        var (oldTaskId, _) = await SeedClaimTaskAsync(
            normalContext,
            ClaimTaskStatuses.Published,
            now.AddMinutes(-10),
            [ClaimRoleKeys.Timing]);
        var (newTaskId, _) = await SeedClaimTaskAsync(
            normalContext,
            ClaimTaskStatuses.Published,
            now.AddMinutes(10),
            [ClaimRoleKeys.Timing]);
        var (middleTaskId, _) = await SeedClaimTaskAsync(
            normalContext,
            ClaimTaskStatuses.Published,
            now,
            [ClaimRoleKeys.Timing]);
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var response = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?page=1&page_size=20",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var document = await ReadJsonAsync(response);
        Assert.Equal(
            [newTaskId, middleTaskId, oldTaskId],
            document.RootElement.GetProperty("items")
                .EnumerateArray()
                .Select(item => item.GetProperty("task_id").GetInt64())
                .ToArray());
    }

    /// <summary>
    /// Verifies concurrent first reads do not duplicate the on-demand Demo task for a tenant.
    /// </summary>
    [Fact]
    public async Task ClaimServiceDemoProvisioning_IsIdempotentUnderConcurrentReads()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        var pendingResponses = Enumerable.Range(0, 6)
            .Select(_ => SendClaimInternalAsync(
                client,
                "/internal/claiming/tasks?include_demo=true",
                SekaiInternalAuthDefaults.ClaimTasksReadScope,
                normalContext))
            .ToArray();
        var responses = await Task.WhenAll(pendingResponses);
        try
        {
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        await using var dbContext = fixture.CreateDbContext();
        var demoTask = await dbContext.ClaimTasks.SingleAsync(task =>
            task.TenantId == normalContext.TenantId
            && task.IsDemo
            && task.Status == ClaimTaskStatuses.Published);
        var roleCount = await dbContext.ClaimTaskRoles.CountAsync(role =>
            role.TenantId == normalContext.TenantId
            && role.TaskId == demoTask.Id);
        Assert.Equal(5, roleCount);
    }

    /// <summary>
    /// Verifies Demo reads keep one future rolling task available while retaining unexpired open Demo tasks.
    /// </summary>
    [Fact]
    public async Task ClaimServiceDemoProvisioning_CreatesNextRollingDemoWhenCurrentDemoIsOpen()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var openDemoTaskId = await SeedDemoTaskAsync(
            normalContext.TenantId,
            DateTimeOffset.UtcNow.AddMinutes(-4));
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        var beforeRead = DateTimeOffset.UtcNow;
        using var response = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?include_demo=true",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var dbContext = fixture.CreateDbContext();
        var activeDemoTasks = await dbContext.ClaimTasks
            .Where(task =>
                task.TenantId == normalContext.TenantId
                && task.IsDemo
                && task.DeletedAt == null)
            .OrderBy(task => task.UnlockAt)
            .ToArrayAsync();
        Assert.Equal(2, activeDemoTasks.Length);
        Assert.Contains(activeDemoTasks, task => task.Id == openDemoTaskId);
        Assert.Contains(activeDemoTasks, task =>
            task.UnlockAt > beforeRead
            && task.UnlockAt <= beforeRead.Add(ClaimDemoMaintenance.RollInterval).AddSeconds(1));
    }

    /// <summary>
    /// Verifies Demo reads hide tasks that have been open for five minutes and replace them with a fresh rolling task.
    /// </summary>
    [Fact]
    public async Task ClaimServiceDemoProvisioning_SoftDeletesExpiredDemoTasks()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var expiredDemoTaskId = await SeedDemoTaskAsync(
            normalContext.TenantId,
            DateTimeOffset.UtcNow.Subtract(ClaimDemoMaintenance.RetentionAfterUnlock).AddSeconds(-10));
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var response = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks?include_demo=true",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var dbContext = fixture.CreateDbContext();
        var expiredDemoTask = await dbContext.ClaimTasks.SingleAsync(task => task.Id == expiredDemoTaskId);
        Assert.NotNull(expiredDemoTask.DeletedAt);
        var activeDemoTasks = await dbContext.ClaimTasks
            .Where(task =>
                task.TenantId == normalContext.TenantId
                && task.IsDemo
                && task.DeletedAt == null)
            .ToArrayAsync();
        Assert.Single(activeDemoTasks);
        Assert.True(activeDemoTasks[0].UnlockAt > DateTimeOffset.UtcNow.AddSeconds(-1));
    }

    /// <summary>
    /// Verifies assignment projections expose winner nicknames and the current user's active results.
    /// </summary>
    [Fact]
    public async Task ClaimServiceReadModels_ReturnAssignmentNicknamesAndMyAssignments()
    {
        var normalContext = await GetNormalUserContextAsync();
        var (taskId, assignmentId) = await SeedClaimAssignmentAsync(normalContext);
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var detail = await SendClaimInternalAsync(
            client,
            $"/internal/claiming/tasks/{taskId}",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var detailJson = await ReadJsonAsync(detail);
        var assignment = detailJson.RootElement.GetProperty("roles")[0].GetProperty("assignment");
        Assert.Equal(ClaimTaskRoleStatusAssigned, detailJson.RootElement.GetProperty("roles")[0].GetProperty("status").GetString());
        Assert.Equal(assignmentId, assignment.GetProperty("assignment_id").GetInt64());
        Assert.Equal("集成测试普通用户", assignment.GetProperty("nickname").GetString());

        using var myAssignments = await SendClaimInternalAsync(
            client,
            "/internal/claiming/my-assignments?page=1&page_size=20",
            SekaiInternalAuthDefaults.ClaimAssignmentsReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, myAssignments.StatusCode);
        var myAssignmentsJson = await ReadJsonAsync(myAssignments);
        var item = myAssignmentsJson.RootElement.GetProperty("items")
            .EnumerateArray()
            .Single(row => row.GetProperty("assignment_id").GetInt64() == assignmentId);
        Assert.Equal(taskId, item.GetProperty("task_id").GetInt64());
        Assert.Equal(ClaimRoleKeys.Timing, item.GetProperty("role_key").GetString());

        using var invalidPage = await SendClaimInternalAsync(
            client,
            "/internal/claiming/my-assignments?page=101&page_size=100",
            SekaiInternalAuthDefaults.ClaimAssignmentsReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.BadRequest, invalidPage.StatusCode);
    }

    /// <summary>
    /// Verifies queued claim submissions assign the first available preference and allow the same user to claim another role later.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_AssignsPreferencesAndAllowsMultipleRolesPerTask()
    {
        var (normalContext, adminContext) = await CreateIsolatedTenantContextsAsync();
        var (taskId, timingRoleId, proofreadingRoleId) = await SeedUnlockedClaimTaskAsync(normalContext);
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var firstClaim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{taskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token",
                role_choices = new[]
                {
                    new { task_role_id = timingRoleId, preference_order = 1 },
                    new { task_role_id = proofreadingRoleId, preference_order = 2 }
                }
            },
            clientIp: "203.0.113.10");
        Assert.Equal(HttpStatusCode.OK, firstClaim.StatusCode);
        var firstClaimJson = await ReadJsonAsync(firstClaim);
        Assert.Equal(ClaimAttemptResults.Succeeded, firstClaimJson.RootElement.GetProperty("result").GetString());
        Assert.Equal(timingRoleId, firstClaimJson.RootElement.GetProperty("assigned_task_role_id").GetInt64());

        using var secondClaim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{taskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token-2",
                role_choices = new[]
                {
                    new { task_role_id = timingRoleId, preference_order = 1 },
                    new { task_role_id = proofreadingRoleId, preference_order = 2 }
                }
            },
            clientIp: "203.0.113.11");
        Assert.Equal(HttpStatusCode.OK, secondClaim.StatusCode);
        var secondClaimJson = await ReadJsonAsync(secondClaim);
        Assert.Equal(ClaimAttemptResults.Succeeded, secondClaimJson.RootElement.GetProperty("result").GetString());
        Assert.Equal(proofreadingRoleId, secondClaimJson.RootElement.GetProperty("assigned_task_role_id").GetInt64());

        await using var dbContext = fixture.CreateDbContext();
        var activeAssignments = await dbContext.ClaimAssignments
            .Where(assignment => assignment.TaskId == taskId && assignment.Status == ClaimAssignmentStatuses.Active)
            .OrderBy(assignment => assignment.AssignedAt)
            .ToArrayAsync();
        Assert.Equal(2, activeAssignments.Length);
        Assert.All(activeAssignments, assignment => Assert.Equal(normalContext.UserId, assignment.UserId));

        using var attempts = await SendClaimInternalAsync(
            client,
            $"/internal/claiming/attempts?task_id={taskId}",
            SekaiInternalAuthDefaults.ClaimAttemptsReadScope,
            normalContext);
        Assert.Equal(HttpStatusCode.OK, attempts.StatusCode);
        var attemptsJson = await ReadJsonAsync(attempts);
        Assert.Equal(2, attemptsJson.RootElement.GetProperty("total").GetInt32());
        var publicAttempt = attemptsJson.RootElement.GetProperty("items").EnumerateArray().First();
        Assert.False(publicAttempt.TryGetProperty("client_ip", out _));
        Assert.False(publicAttempt.TryGetProperty("captcha_code", out _));

        using var audit = await SendClaimInternalAsync(
            client,
            $"/internal/claiming/admin/attempts?task_id={taskId}",
            SekaiInternalAuthDefaults.ClaimAttemptsAuditReadScope,
            adminContext);
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var auditJson = await ReadJsonAsync(audit);
        var auditAttempt = auditJson.RootElement.GetProperty("items").EnumerateArray()
            .First(item => item.GetProperty("attempt_id").GetInt64() == firstClaimJson.RootElement.GetProperty("attempt_id").GetInt64());
        Assert.Equal("203.0.113.10", auditAttempt.GetProperty("client_ip").GetString());
        Assert.Equal("M4_STUB_ACCEPTED", auditAttempt.GetProperty("captcha_code").GetString());
        Assert.Contains("Local captcha stub accepted", auditAttempt.GetProperty("diagnostic_summary").GetString());
    }

    /// <summary>
    /// Verifies serialized claim decisions keep only one active winner for one role under concurrent submissions.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_SerializesConcurrentClaimsForSameRole()
    {
        var (normalContext, adminContext) = await CreateIsolatedTenantContextsAsync();
        var (taskId, timingRoleId, _) = await SeedUnlockedClaimTaskAsync(normalContext);
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        var responses = await Task.WhenAll(
            SendClaimInternalAsync(
                client,
                HttpMethod.Post,
                $"/internal/claiming/tasks/{taskId}/claim",
                SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
                normalContext,
                new
                {
                    captcha_verify_param = "m4-stub-token-a",
                    role_choices = new[] { new { task_role_id = timingRoleId, preference_order = 1 } }
                }),
            SendClaimInternalAsync(
                client,
                HttpMethod.Post,
                $"/internal/claiming/tasks/{taskId}/claim",
                SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
                adminContext,
                new
                {
                    captcha_verify_param = "m4-stub-token-b",
                    role_choices = new[] { new { task_role_id = timingRoleId, preference_order = 1 } }
                }));
        try
        {
            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            var results = new List<string>();
            foreach (var response in responses)
            {
                using var json = await ReadJsonAsync(response);
                results.Add(json.RootElement.GetProperty("result").GetString()!);
            }

            Assert.Contains(ClaimAttemptResults.Succeeded, results);
            Assert.Contains(ClaimAttemptResults.NoAvailableRole, results);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        await using var dbContext = fixture.CreateDbContext();
        Assert.Equal(1, await dbContext.ClaimAssignments.CountAsync(assignment =>
            assignment.TaskRoleId == timingRoleId
            && assignment.Status == ClaimAssignmentStatuses.Active));
    }

    /// <summary>
    /// Verifies task-level claim failures are decided and preserve unevaluated role choices for replay.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_ReturnsTaskLevelFailuresAndValidatesRequests()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var (lockedTaskId, lockedRoleIds) = await SeedClaimTaskAsync(
            normalContext,
            ClaimTaskStatuses.Published,
            DateTimeOffset.UtcNow.AddMinutes(10),
            [ClaimRoleKeys.Timing]);
        var lockedRoleId = lockedRoleIds[ClaimRoleKeys.Timing];
        var (cancelledTaskId, cancelledRoleIds) = await SeedClaimTaskAsync(
            normalContext,
            ClaimTaskStatuses.Cancelled,
            DateTimeOffset.UtcNow.AddMinutes(-10),
            [ClaimRoleKeys.Proofreading]);
        var cancelledRoleId = cancelledRoleIds[ClaimRoleKeys.Proofreading];
        var expiredDemoTaskId = await SeedDemoTaskAsync(
            normalContext.TenantId,
            DateTimeOffset.UtcNow.Subtract(ClaimDemoMaintenance.RetentionAfterUnlock).AddSeconds(-10));
        long expiredDemoRoleId;
        await using (var setupDbContext = fixture.CreateDbContext())
        {
            expiredDemoRoleId = await setupDbContext.ClaimTaskRoles
                .Where(role => role.TaskId == expiredDemoTaskId)
                .Select(role => role.Id)
                .FirstAsync();
        }
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var expiredDemoClaim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{expiredDemoTaskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token",
                role_choices = new[] { new { task_role_id = expiredDemoRoleId, preference_order = 1 } }
            });
        Assert.Equal(HttpStatusCode.NotFound, expiredDemoClaim.StatusCode);

        using var lockedClaim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{lockedTaskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token",
                role_choices = new[] { new { task_role_id = lockedRoleId, preference_order = 1 } }
            });
        Assert.Equal(HttpStatusCode.OK, lockedClaim.StatusCode);
        var lockedJson = await ReadJsonAsync(lockedClaim);
        Assert.Equal(ClaimAttemptResults.NotUnlocked, lockedJson.RootElement.GetProperty("result").GetString());

        using var cancelledClaim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{cancelledTaskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
                {
                    captcha_verify_param = "m4-stub-token",
                    role_choices = new[] { new { task_role_id = cancelledRoleId, preference_order = 1 } }
                });
        Assert.Equal(HttpStatusCode.OK, cancelledClaim.StatusCode);
        var cancelledJson = await ReadJsonAsync(cancelledClaim);
        Assert.Equal(ClaimAttemptResults.Cancelled, cancelledJson.RootElement.GetProperty("result").GetString());

        using var invalidChoice = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{lockedTaskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token",
                role_choices = new[] { new { task_role_id = cancelledRoleId, preference_order = 1 } }
            });
        Assert.Equal(HttpStatusCode.BadRequest, invalidChoice.StatusCode);

        using var missingReceivedAt = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{lockedTaskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token",
                role_choices = new[] { new { task_role_id = lockedRoleId, preference_order = 1 } }
            },
            includeReceivedAt: false);
        Assert.Equal(HttpStatusCode.BadRequest, missingReceivedAt.StatusCode);

        await using var dbContext = fixture.CreateDbContext();
        var lockedAttemptId = lockedJson.RootElement.GetProperty("attempt_id").GetInt64();
        var lockedChoice = await dbContext.ClaimAttemptChoices.SingleAsync(choice => choice.AttemptId == lockedAttemptId);
        Assert.Equal(ClaimAttemptChoiceResults.NotEvaluated, lockedChoice.Result);
    }

    /// <summary>
    /// Verifies claim unlock checks use the API arrival time rather than delayed consumer time.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_UsesReceivedAtForUnlockDecision()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var unlockAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        var (taskId, roleIds) = await SeedClaimTaskAsync(
            normalContext,
            ClaimTaskStatuses.Published,
            unlockAt,
            [ClaimRoleKeys.Timing]);
        var roleId = roleIds[ClaimRoleKeys.Timing];
        await using var claimFactory = new ClaimServiceFactory(fixture.ConnectionString);
        using var client = claimFactory.CreateClient();

        using var claim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{taskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "m4-stub-token",
                role_choices = new[] { new { task_role_id = roleId, preference_order = 1 } }
            },
            receivedAt: unlockAt.AddSeconds(-1));
        Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
        var json = await ReadJsonAsync(claim);
        Assert.Equal(ClaimAttemptResults.NotUnlocked, json.RootElement.GetProperty("result").GetString());
    }

    /// <summary>
    /// Verifies the captcha config endpoint emits fresh encrypted scene IDs without exposing the key.
    /// </summary>
    [Fact]
    public async Task ClaimServiceCaptchaConfig_ReturnsEncryptedSceneIdWhenEKeyIsConfigured()
    {
        var userContext = await GetNormalUserContextAsync();
        await using var claimFactory = new ClaimServiceFactory(
            fixture.ConnectionString,
            CreateAliyunVerifierConfiguration());
        using var client = claimFactory.CreateClient();

        using var first = await SendClaimInternalAsync(
            client,
            "/internal/claiming/captcha/config",
            SekaiInternalAuthDefaults.ClaimCaptchaConfigReadScope,
            userContext);
        using var second = await SendClaimInternalAsync(
            client,
            "/internal/claiming/captcha/config",
            SekaiInternalAuthDefaults.ClaimCaptchaConfigReadScope,
            userContext);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var firstJson = await ReadJsonAsync(first);
        var secondJson = await ReadJsonAsync(second);
        var encryptedSceneId = firstJson.RootElement.GetProperty("encrypted_scene_id").GetString();
        Assert.False(string.IsNullOrWhiteSpace(encryptedSceneId));
        Assert.NotEqual(encryptedSceneId, secondJson.RootElement.GetProperty("encrypted_scene_id").GetString());
        Assert.True(firstJson.RootElement.GetProperty("encrypted_scene_id_expires_at").GetDateTimeOffset() > DateTimeOffset.UtcNow);
        Assert.DoesNotContain(CreateTestEKey(), firstJson.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies Aliyun provider success writes assignment and captcha audit fields through the fake SDK seam.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_UsesAliyunVerifierGatewayForSuccess()
    {
        var (normalContext, adminContext) = await CreateIsolatedTenantContextsAsync();
        var (taskId, timingRoleId, _) = await SeedUnlockedClaimTaskAsync(normalContext);
        var fakeGateway = new FakeAliyunCaptchaGateway(_ => new AliyunCaptchaGatewayResult(
            true,
            "aliyun-request-1",
            "Success",
            "ok",
            true,
            "T001",
            "certify-1"));
        await using var claimFactory = new ClaimServiceFactory(
            fixture.ConnectionString,
            CreateAliyunVerifierConfiguration(),
            services =>
            {
                services.RemoveAll<IAliyunCaptchaGateway>();
                services.AddSingleton<IAliyunCaptchaGateway>(fakeGateway);
            });
        using var client = claimFactory.CreateClient();

        using var claim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{taskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "aliyun-token",
                role_choices = new[] { new { task_role_id = timingRoleId, preference_order = 1 } }
            });

        Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
        var claimJson = await ReadJsonAsync(claim);
        Assert.Equal(ClaimAttemptResults.Succeeded, claimJson.RootElement.GetProperty("result").GetString());
        Assert.Equal(timingRoleId, claimJson.RootElement.GetProperty("assigned_task_role_id").GetInt64());
        var request = Assert.Single(fakeGateway.Requests);
        Assert.Equal("aliyun-token", request.CaptchaVerifyParam);
        Assert.Equal("test-captcha-scene", request.SceneId);

        using var audit = await SendClaimInternalAsync(
            client,
            $"/internal/claiming/admin/attempts?task_id={taskId}",
            SekaiInternalAuthDefaults.ClaimAttemptsAuditReadScope,
            adminContext);
        Assert.Equal(HttpStatusCode.OK, audit.StatusCode);
        var auditJson = await ReadJsonAsync(audit);
        var attempt = Assert.Single(auditJson.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal("aliyun-request-1", attempt.GetProperty("captcha_request_id").GetString());
        Assert.Equal("Success", attempt.GetProperty("captcha_code").GetString());
        Assert.Equal("T001", attempt.GetProperty("captcha_verify_code").GetString());
        Assert.Equal("certify-1", attempt.GetProperty("captcha_certify_id").GetString());
        Assert.Contains("Aliyun captcha verification passed", attempt.GetProperty("diagnostic_summary").GetString());
    }

    /// <summary>
    /// Verifies Aliyun provider verification failures keep choices unevaluated and do not assign roles.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_RejectsAliyunFailedVerification()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var (taskId, timingRoleId, _) = await SeedUnlockedClaimTaskAsync(normalContext);
        await using var claimFactory = new ClaimServiceFactory(
            fixture.ConnectionString,
            CreateAliyunVerifierConfiguration(),
            services =>
            {
                services.RemoveAll<IAliyunCaptchaGateway>();
                services.AddSingleton<IAliyunCaptchaGateway>(new FakeAliyunCaptchaGateway(_ => new AliyunCaptchaGatewayResult(
                    true,
                    "aliyun-request-failed",
                    "Success",
                    "failed",
                    false,
                    "F001",
                    "certify-failed")));
            });
        using var client = claimFactory.CreateClient();

        using var claim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{taskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "aliyun-token-failed",
                role_choices = new[] { new { task_role_id = timingRoleId, preference_order = 1 } }
            });

        Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
        var claimJson = await ReadJsonAsync(claim);
        Assert.Equal(ClaimAttemptResults.CaptchaFailed, claimJson.RootElement.GetProperty("result").GetString());
        var attemptId = claimJson.RootElement.GetProperty("attempt_id").GetInt64();

        await using var dbContext = fixture.CreateDbContext();
        Assert.Equal(0, await dbContext.ClaimAssignments.CountAsync(assignment => assignment.TaskRoleId == timingRoleId));
        var choice = await dbContext.ClaimAttemptChoices.SingleAsync(item => item.AttemptId == attemptId);
        Assert.Equal(ClaimAttemptChoiceResults.NotEvaluated, choice.Result);
        var attempt = await dbContext.ClaimAttempts.SingleAsync(item => item.Id == attemptId);
        Assert.Equal("aliyun-request-failed", attempt.CaptchaRequestId);
        Assert.Equal("Success", attempt.CaptchaCode);
        Assert.Equal("F001", attempt.CaptchaVerifyCode);
        Assert.Equal("certify-failed", attempt.CaptchaCertifyId);
        Assert.Contains("Aliyun captcha verification failed", attempt.Metadata, StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies Aliyun SDK errors are audited as captcha failures without leaking raw captcha evidence.
    /// </summary>
    [Fact]
    public async Task ClaimServiceClaimFlow_RejectsAliyunSdkExceptions()
    {
        var (normalContext, _) = await CreateIsolatedTenantContextsAsync();
        var (taskId, timingRoleId, _) = await SeedUnlockedClaimTaskAsync(normalContext);
        await using var claimFactory = new ClaimServiceFactory(
            fixture.ConnectionString,
            CreateAliyunVerifierConfiguration(),
            services =>
            {
                services.RemoveAll<IAliyunCaptchaGateway>();
                services.AddSingleton<IAliyunCaptchaGateway>(new FakeAliyunCaptchaGateway(_ => throw new InvalidOperationException("fake sdk fault")));
            });
        using var client = claimFactory.CreateClient();

        using var claim = await SendClaimInternalAsync(
            client,
            HttpMethod.Post,
            $"/internal/claiming/tasks/{taskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope,
            normalContext,
            new
            {
                captcha_verify_param = "aliyun-token-exception",
                role_choices = new[] { new { task_role_id = timingRoleId, preference_order = 1 } }
            });

        Assert.Equal(HttpStatusCode.OK, claim.StatusCode);
        var claimJson = await ReadJsonAsync(claim);
        Assert.Equal(ClaimAttemptResults.CaptchaFailed, claimJson.RootElement.GetProperty("result").GetString());
        var attemptId = claimJson.RootElement.GetProperty("attempt_id").GetInt64();

        await using var dbContext = fixture.CreateDbContext();
        var attempt = await dbContext.ClaimAttempts.SingleAsync(item => item.Id == attemptId);
        Assert.Equal("ALIYUN_SDK_EXCEPTION", attempt.CaptchaCode);
        Assert.DoesNotContain("aliyun-token-exception", attempt.Metadata, StringComparison.Ordinal);
        Assert.Equal(0, await dbContext.ClaimAssignments.CountAsync(assignment => assignment.TaskRoleId == timingRoleId));
    }

    /// <summary>
    /// Verifies the Aliyun SDK gateway fails fast when required production secrets are missing.
    /// </summary>
    [Fact]
    public void AliyunCaptchaSdkGateway_RequiresProductionConfiguration()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new AliyunCaptchaSdkGateway(Options.Create(new ClaimCaptchaOptions
            {
                VerifierProvider = "aliyun",
                AccessKeyId = "test-access-key-id",
                AccessKeySecret = "test-access-key-secret",
                SceneId = "test-scene-id",
                Endpoint = "captcha.cn-shanghai.aliyuncs.com",
                EKey = string.Empty
            })));
    }

    /// <summary>
    /// Verifies captcha options validation covers frontend contract and Aliyun verifier settings.
    /// </summary>
    [Fact]
    public void ClaimCaptchaOptionsValidator_RejectsInvalidFrontendAndVerifierConfiguration()
    {
        var validator = new ClaimCaptchaOptionsValidator();
        var result = validator.Validate(null, new ClaimCaptchaOptions
        {
            Provider = "aliyun",
            VerifierProvider = "aliyun",
            Region = "sgp",
            Prefix = "",
            SceneId = "test-scene-id",
            Endpoint = "captcha.cn-shanghai.aliyuncs.com",
            ScriptUrl = "http://example.invalid/AliyunCaptcha.js",
            Mode = "slide",
            AccessKeyId = "test-access-key-id",
            AccessKeySecret = "test-access-key-secret",
            EKey = "not-base64",
            EncryptedSceneIdTtlSeconds = 90000
        });

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, failure => failure.Contains("Captcha:Prefix", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("Captcha:Endpoint", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("Captcha:ScriptUrl", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("Captcha:Mode", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("Captcha:EKey", StringComparison.Ordinal));
        Assert.Contains(result.Failures, failure => failure.Contains("Captcha:EncryptedSceneIdTtlSeconds", StringComparison.Ordinal));
    }

    /// <summary>
    /// Verifies the aggregate internal-service health endpoint includes Claim Service.
    /// </summary>
    [Fact]
    public async Task ApiInternalServicesHealth_IncludesClaimService()
    {
        using var claimHandler = new FakeClaimServiceHandler();
        await using var authFactory = new AuthServiceFactory(fixture.ConnectionString);
        await using var apiFactory = new ApiServiceFactory(fixture.ConnectionString, authFactory, claimHandler);
        using var client = apiFactory.CreateClient();

        using var response = await client.GetAsync("/api/internal-services/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadJsonAsync(response);
        Assert.Contains(json.RootElement.GetProperty("services").EnumerateArray(), service =>
            service.GetProperty("service").GetString() == "claim-service"
            && service.GetProperty("healthy").GetBoolean());
    }

    private static ClaimAttempt CreateSucceededAttempt(
        long tenantId,
        long taskId,
        long userId,
        long taskRoleId,
        DateTimeOffset now,
        long arrivalSequence)
    {
        return new ClaimAttempt
        {
            TenantId = tenantId,
            TaskId = taskId,
            UserId = userId,
            ReceivedAt = now.AddMilliseconds(arrivalSequence),
            ArrivalSequence = arrivalSequence,
            DecidedAt = now.AddMilliseconds(arrivalSequence + 1),
            Result = ClaimAttemptResults.Succeeded,
            AssignedTaskRoleId = taskRoleId,
            CaptchaRequestId = $"request-{arrivalSequence}",
            CaptchaCode = "Success",
            CaptchaVerifyCode = "T001",
            CaptchaCertifyId = $"certify-{arrivalSequence}",
            TraceId = $"trace-{arrivalSequence}",
            CreatedAt = now.AddMilliseconds(arrivalSequence)
        };
    }

    private async Task<UserContext> GetNormalUserContextAsync()
    {
        await using var dbContext = fixture.CreateDbContext();
        var tenant = await dbContext.Tenants.SingleAsync(item => item.Name == IntegrationTestDatabaseFixture.TenantName);
        var user = await dbContext.Users.SingleAsync(item => item.QqId == IntegrationTestDatabaseFixture.NormalUserQqId);
        return new UserContext(user.Id, tenant.Id);
    }

    private async Task<UserContext> GetTenantAdminUserContextAsync()
    {
        await using var dbContext = fixture.CreateDbContext();
        var tenant = await dbContext.Tenants.SingleAsync(item => item.Name == IntegrationTestDatabaseFixture.TenantName);
        var user = await dbContext.Users.SingleAsync(item => item.QqId == IntegrationTestDatabaseFixture.TenantAdminQqId);
        return new UserContext(user.Id, tenant.Id);
    }

    private async Task<(UserContext NormalContext, UserContext AdminContext)> CreateIsolatedTenantContextsAsync()
    {
        await using var dbContext = fixture.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        var tenant = new Tenant
        {
            Name = $"抢活隔离测试租户 {Guid.NewGuid():N}"
        };
        var normalUser = new User
        {
            DisplayName = "抢活隔离普通用户",
            CreatedAt = now,
            UpdatedAt = now
        };
        var adminUser = new User
        {
            DisplayName = "抢活隔离管理员",
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.AddRange(tenant, normalUser, adminUser);
        await dbContext.SaveChangesAsync();

        dbContext.UserTenants.AddRange(
            new UserTenant
            {
                TenantId = tenant.Id,
                UserId = normalUser.Id,
                Role = UserTenantRoles.Normal,
                Status = UserTenantStatuses.Active,
                CreatedAt = now,
                UpdatedAt = now
            },
            new UserTenant
            {
                TenantId = tenant.Id,
                UserId = adminUser.Id,
                Role = UserTenantRoles.Admin,
                Status = UserTenantStatuses.Active,
                CreatedAt = now,
                UpdatedAt = now
            });
        await dbContext.SaveChangesAsync();
        return (new UserContext(normalUser.Id, tenant.Id), new UserContext(adminUser.Id, tenant.Id));
    }

    private async Task<int> CountDemoTasksAsync(long tenantId)
    {
        await using var dbContext = fixture.CreateDbContext();
        return await dbContext.ClaimTasks.CountAsync(task => task.TenantId == tenantId && task.IsDemo);
    }

    private async Task<int> CountActiveDemoTasksAsync(long tenantId)
    {
        await using var dbContext = fixture.CreateDbContext();
        return await dbContext.ClaimTasks.CountAsync(task =>
            task.TenantId == tenantId
            && task.IsDemo
            && task.DeletedAt == null);
    }

    private async Task<long> SeedDemoTaskAsync(long tenantId, DateTimeOffset unlockAt)
    {
        await using var dbContext = fixture.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        var task = new ClaimTask
        {
            TenantId = tenantId,
            Title = "抢活 Demo 任务",
            Description = "rolling demo test",
            WordCount = 1200,
            DeadlineAt = unlockAt.Add(ClaimDemoMaintenance.RetentionAfterUnlock),
            UnlockAt = unlockAt,
            Status = ClaimTaskStatuses.Published,
            IsDemo = true,
            CreatedBy = null,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTasks.Add(task);
        await dbContext.SaveChangesAsync();

        foreach (var role in ClaimRoleCatalog.All)
        {
            dbContext.ClaimTaskRoles.Add(new ClaimTaskRole
            {
                TenantId = tenantId,
                TaskId = task.Id,
                RoleKey = role.Key,
                RoleLabel = role.Label,
                SortOrder = role.SortOrder,
                CreatedAt = now,
                UpdatedAt = now
            });
        }

        await dbContext.SaveChangesAsync();
        return task.Id;
    }

    private async Task<(long TaskId, long AssignmentId)> SeedClaimAssignmentAsync(UserContext userContext)
    {
        await using var dbContext = fixture.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N");
        var task = new ClaimTask
        {
            TenantId = userContext.TenantId,
            Title = $"抢活结果投影任务 {suffix}",
            Description = "assignment projection test",
            WordCount = 800,
            DeadlineAt = now.AddDays(1),
            UnlockAt = now.AddMinutes(-1),
            Status = ClaimTaskStatuses.Published,
            IsDemo = false,
            CreatedBy = userContext.UserId,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTasks.Add(task);
        await dbContext.SaveChangesAsync();

        var role = new ClaimTaskRole
        {
            TenantId = userContext.TenantId,
            TaskId = task.Id,
            RoleKey = ClaimRoleKeys.Timing,
            RoleLabel = "时轴",
            SortOrder = 3,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTaskRoles.Add(role);
        await dbContext.SaveChangesAsync();

        var attempt = CreateSucceededAttempt(userContext.TenantId, task.Id, userContext.UserId, role.Id, now, 900_000 + task.Id);
        dbContext.ClaimAttempts.Add(attempt);
        await dbContext.SaveChangesAsync();

        var assignment = new ClaimAssignment
        {
            TenantId = userContext.TenantId,
            TaskId = task.Id,
            TaskRoleId = role.Id,
            UserId = userContext.UserId,
            AttemptId = attempt.Id,
            AssignedAt = now,
            Status = ClaimAssignmentStatuses.Active,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimAssignments.Add(assignment);
        await dbContext.SaveChangesAsync();
        return (task.Id, assignment.Id);
    }

    private async Task<(long TaskId, long TimingRoleId, long ProofreadingRoleId)> SeedUnlockedClaimTaskAsync(
        UserContext userContext)
    {
        var (taskId, roleIds) = await SeedClaimTaskAsync(
            userContext,
            ClaimTaskStatuses.Published,
            DateTimeOffset.UtcNow.AddMinutes(-1),
            [ClaimRoleKeys.Timing, ClaimRoleKeys.Proofreading]);
        return (taskId, roleIds[ClaimRoleKeys.Timing], roleIds[ClaimRoleKeys.Proofreading]);
    }

    private async Task<(long TaskId, Dictionary<string, long> RoleIds)> SeedClaimTaskAsync(
        UserContext userContext,
        string status,
        DateTimeOffset unlockAt,
        IReadOnlyList<string> roleKeys)
    {
        await using var dbContext = fixture.CreateDbContext();
        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N");
        var task = new ClaimTask
        {
            TenantId = userContext.TenantId,
            Title = $"抢活提交测试任务 {suffix}",
            Description = "claim submission test",
            WordCount = 600,
            DeadlineAt = now.AddDays(1),
            UnlockAt = unlockAt,
            Status = status,
            IsDemo = false,
            CreatedBy = userContext.UserId,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTasks.Add(task);
        await dbContext.SaveChangesAsync();

        var roleIds = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var roleKey in roleKeys)
        {
            var roleDefinition = roleKey switch
            {
                ClaimRoleKeys.Timing => (Label: "时轴", SortOrder: 3),
                ClaimRoleKeys.Proofreading => (Label: "校对", SortOrder: 2),
                ClaimRoleKeys.TranslationApproval => (Label: "翻译（合意）", SortOrder: 1),
                ClaimRoleKeys.TimingReview => (Label: "轴校", SortOrder: 4),
                ClaimRoleKeys.Typesetting => (Label: "嵌字", SortOrder: 5),
                _ => throw new InvalidOperationException($"Unknown role key {roleKey}.")
            };
            var role = new ClaimTaskRole
            {
                TenantId = userContext.TenantId,
                TaskId = task.Id,
                RoleKey = roleKey,
                RoleLabel = roleDefinition.Label,
                SortOrder = roleDefinition.SortOrder,
                CreatedAt = now,
                UpdatedAt = now
            };
            dbContext.ClaimTaskRoles.Add(role);
            await dbContext.SaveChangesAsync();
            roleIds[roleKey] = role.Id;
        }

        return (task.Id, roleIds);
    }

    private static async Task<HttpResponseMessage> SendClaimInternalAsync(
        HttpClient client,
        string path,
        string scope,
        UserContext userContext)
    {
        return await SendClaimInternalAsync(client, HttpMethod.Get, path, scope, userContext);
    }

    private static async Task<HttpResponseMessage> SendClaimInternalAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string scope,
        UserContext userContext,
        object? body = null,
        string? clientIp = null,
        DateTimeOffset? receivedAt = null,
        bool includeReceivedAt = true)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            IntegrationTestInternalAuth.Issue(
                SekaiInternalAuthDefaults.ApiServiceActor,
                SekaiInternalAuthDefaults.ClaimServiceActor,
                scope,
                userContext.UserId,
                userContext.TenantId));
        if (includeReceivedAt)
        {
            request.Headers.TryAddWithoutValidation(
                SekaiHeaders.ClaimReceivedAt,
                (receivedAt ?? DateTimeOffset.UtcNow).ToString("O"));
        }
        if (clientIp is not null)
        {
            request.Headers.TryAddWithoutValidation(SekaiHeaders.ClientIp, clientIp);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    private static async Task<LoginResult> LoginAsync(HttpClient client, string username, string password)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username,
            password
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadJsonAsync(response);
        if (json.RootElement.GetProperty("current_tenant").ValueKind == JsonValueKind.Null)
        {
            return await SwitchToDefaultTenantAsync(client, json);
        }

        return new LoginResult(
            json.RootElement.GetProperty("access_token").GetString()!,
            json.RootElement.GetProperty("user").GetProperty("id").GetInt64(),
            json.RootElement.GetProperty("current_tenant").GetProperty("id").GetInt64());
    }

    private static async Task<LoginResult> SwitchToDefaultTenantAsync(HttpClient client, JsonDocument loginJson)
    {
        var accessToken = loginJson.RootElement.GetProperty("access_token").GetString()!;
        var defaultTenantId = loginJson.RootElement.GetProperty("tenants")
            .EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == IntegrationTestDatabaseFixture.TenantName)
            .GetProperty("id")
            .GetInt64();

        using var switchResponse = await SendWithBearerAsync(
            client,
            HttpMethod.Put,
            "/api/auth/current-tenant",
            accessToken,
            JsonSerializer.Serialize(new { tenant_id = defaultTenantId }));
        Assert.Equal(HttpStatusCode.OK, switchResponse.StatusCode);
        var switchJson = await ReadJsonAsync(switchResponse);
        return new LoginResult(
            switchJson.RootElement.GetProperty("access_token").GetString()!,
            switchJson.RootElement.GetProperty("user").GetProperty("id").GetInt64(),
            switchJson.RootElement.GetProperty("current_tenant").GetProperty("id").GetInt64());
    }

    private static async Task<LoginWithoutTenantResult> LoginWithoutTenantAsync(
        HttpClient client,
        string username,
        string password)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username,
            password
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadJsonAsync(response);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("current_tenant").ValueKind);
        return new LoginWithoutTenantResult(json.RootElement.GetProperty("access_token").GetString()!);
    }

    private static Task<HttpResponseMessage> SendWithBearerAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        string token,
        string? body = null,
        string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (forwardedFor is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Forwarded-For", forwardedFor);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var stream = await response.Content.ReadAsStreamAsync();
        return await JsonDocument.ParseAsync(stream);
    }

    private static async Task AssertStandardErrorAsync(HttpResponseMessage response)
    {
        var json = await ReadJsonAsync(response);
        Assert.True(json.RootElement.TryGetProperty("msg", out _));
        Assert.True(json.RootElement.TryGetProperty("trace_id", out _));
    }

    private static void AssertTaskListContains(JsonDocument document, long taskId)
    {
        Assert.Contains(document.RootElement.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("task_id").GetInt64() == taskId);
    }

    private static void AssertTaskListDoesNotContain(JsonDocument document, long taskId)
    {
        Assert.DoesNotContain(document.RootElement.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("task_id").GetInt64() == taskId);
    }

    private static void AssertClaimToken(string? token, string scope, long userId, long tenantId)
    {
        Assert.False(string.IsNullOrWhiteSpace(token));
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.Equal(SekaiInternalAuthDefaults.ApiServiceActor, jwt.Claims.Single(claim =>
            claim.Type == SekaiInternalAuthDefaults.ActorClaimType).Value);
        Assert.Equal(scope, jwt.Claims.Single(claim =>
            claim.Type == SekaiInternalAuthDefaults.ScopeClaimType).Value);
        Assert.Equal(userId.ToString(), jwt.Claims.Single(claim =>
            claim.Type == SekaiInternalAuthDefaults.SubjectUserIdClaimType).Value);
        Assert.Equal(tenantId.ToString(), jwt.Claims.Single(claim =>
            claim.Type == SekaiAuthDefaults.TenantIdClaimType).Value);
        Assert.Contains(SekaiInternalAuthDefaults.ClaimServiceActor, jwt.Audiences);
    }

    private static Dictionary<string, string?> CreateAliyunVerifierConfiguration()
    {
        return new Dictionary<string, string?>
        {
            ["Captcha:VerifierProvider"] = "aliyun",
            ["Captcha:AccessKeyId"] = "test-access-key-id",
            ["Captcha:AccessKeySecret"] = "test-access-key-secret",
            ["Captcha:EKey"] = CreateTestEKey(),
            ["Captcha:EncryptedSceneIdTtlSeconds"] = "300",
            ["Captcha:RequestTimeout"] = "00:00:03"
        };
    }

    private static string CreateTestEKey()
    {
        return Convert.ToBase64String(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());
    }

    /// <summary>
    /// Hosts Auth Service with test configuration and the shared database.
    /// </summary>
    private sealed class AuthServiceFactory(string connectionString) : WebApplicationFactory<AuthServiceProgram>
    {
        /// <summary>
        /// Injects integration-test configuration before Auth Service starts.
        /// </summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(CreateConfiguration(
                    connectionString,
                    SekaiInternalAuthDefaults.AuthServiceActor));
            });
        }
    }

    /// <summary>
    /// Hosts Claim Service with test configuration and the shared database.
    /// </summary>
    private sealed class ClaimServiceFactory(
        string connectionString,
        IReadOnlyDictionary<string, string?>? configurationOverrides = null,
        Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<ClaimServiceProgram>
    {
        /// <summary>
        /// Injects integration-test configuration before Claim Service starts.
        /// </summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                var values = CreateConfiguration(connectionString, SekaiInternalAuthDefaults.ClaimServiceActor);
                values["Captcha:Prefix"] = "test-captcha-prefix";
                values["Captcha:SceneId"] = "test-captcha-scene";
                values["ClaimQueue:Provider"] = "memory";
                values["ClaimQueue:HttpWaitTimeoutSeconds"] = "5";
                configuration.AddInMemoryCollection(values);
                if (configurationOverrides is not null)
                {
                    configuration.AddInMemoryCollection(configurationOverrides);
                }
            });

            if (configureServices is not null)
            {
                builder.ConfigureTestServices(configureServices);
            }
        }
    }

    /// <summary>
    /// Captures Aliyun verifier calls without reaching the real cloud service.
    /// </summary>
    private sealed class FakeAliyunCaptchaGateway(Func<string, AliyunCaptchaGatewayResult> handler) : IAliyunCaptchaGateway
    {
        public List<(string CaptchaVerifyParam, string SceneId)> Requests { get; } = [];

        public Task<AliyunCaptchaGatewayResult> VerifyAsync(
            string captchaVerifyParam,
            string sceneId,
            CancellationToken cancellationToken)
        {
            Requests.Add((captchaVerifyParam, sceneId));
            return Task.FromResult(handler(captchaVerifyParam));
        }
    }

    /// <summary>
    /// Hosts API Service and routes internal HTTP clients to in-memory handlers.
    /// </summary>
    private sealed class ApiServiceFactory(
        string connectionString,
        AuthServiceFactory authFactory,
        FakeClaimServiceHandler claimHandler) : WebApplicationFactory<Program>
    {
        /// <summary>
        /// Injects configuration and replaces internal service HTTP clients for test isolation.
        /// </summary>
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(CreateConfiguration(
                    connectionString,
                    SekaiInternalAuthDefaults.ApiServiceActor,
                    includePrivateKey: true));
            });

            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient("auth-service")
                    .ConfigurePrimaryHttpMessageHandler(() => authFactory.Server.CreateHandler());
                services.AddHttpClient("asset-service")
                    .ConfigurePrimaryHttpMessageHandler(() => new StaticHealthHandler());
                services.AddHttpClient("search-service")
                    .ConfigurePrimaryHttpMessageHandler(() => new StaticHealthHandler());
                services.AddHttpClient("claim-service")
                    .ConfigurePrimaryHttpMessageHandler(() => claimHandler);
            });
        }
    }

    /// <summary>
    /// Captures API Service calls to Claim Service and returns representative claiming responses.
    /// </summary>
    private sealed class FakeClaimServiceHandler : HttpMessageHandler
    {
        /// <summary>
        /// Gets captured Claim Service request summaries.
        /// </summary>
        public List<CapturedRequest> Requests { get; } = [];

        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? "";
            if (path == "/health")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("Healthy", Encoding.UTF8, "text/plain")
                });
            }

            Requests.Add(new CapturedRequest(
                request.Method.Method,
                path,
                request.RequestUri?.Query ?? "",
                request.Headers.Authorization?.Parameter,
                request.Headers.TryGetValues(SekaiHeaders.ClientIp, out var values)
                    ? values.Single()
                    : null,
                request.Headers.TryGetValues(SekaiHeaders.ClaimReceivedAt, out var receivedAtValues)
                    ? receivedAtValues.Single()
                    : null));

            if (path == "/internal/claiming/server-time")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"server_time":"2026-05-22T12:00:00Z"}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (path == "/internal/claiming/tasks")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"items":[],"total":0,"page":1,"page_size":20}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (path == "/internal/claiming/admin/attempts")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"items":[],"total":0,"page":1,"page_size":20}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (path == "/internal/claiming/tasks/123/claim")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
                {
                    Content = new StringContent(
                        """{"result":"pending","task_id":123,"attempt_id":500,"assigned_task_role_id":null,"assignment_id":null,"server_time":"2026-05-22T12:00:01Z"}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent(
                    """{"msg":"测试 Claim Service 未覆盖该路径。","trace_id":"test-trace"}""",
                    Encoding.UTF8,
                    "application/json")
            });
        }
    }

    /// <summary>
    /// Returns healthy responses for internal service health checks not under test.
    /// </summary>
    private sealed class StaticHealthHandler : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("Healthy", Encoding.UTF8, "text/plain")
            });
        }
    }

    private static Dictionary<string, string?> CreateConfiguration(
        string connectionString,
        string actor,
        bool includePrivateKey = false)
    {
        var configuration = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = connectionString,
            ["ConnectionStrings:Redis"] = "localhost:6379",
            ["InternalServices:AuthService"] = "http://auth-service",
            ["InternalServices:AssetService"] = "http://asset-service",
            ["InternalServices:SearchService"] = "http://search-service",
            ["InternalServices:ClaimService"] = "http://claim-service",
            ["Jwt:Issuer"] = "sekai-platform",
            ["Jwt:Audience"] = "sekai-platform",
            ["Jwt:SigningKey"] = "replace-with-local-development-signing-key",
            ["Database:AutoMigrate"] = "false",
            ["Database:Seed"] = "false"
        };
        IntegrationTestInternalAuth.AddConfiguration(configuration, actor, includePrivateKey);
        return configuration;
    }

    private sealed record UserContext(long UserId, long TenantId);

    private sealed record LoginResult(string Token, long UserId, long TenantId);

    private sealed record LoginWithoutTenantResult(string Token);

    private sealed record CapturedRequest(
        string Method,
        string Path,
        string Query,
        string? Token,
        string? ClientIp,
        string? ReceivedAt);
}
