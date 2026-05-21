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
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Http;
using AuthServiceProgram = AuthService::Program;
using ClaimServiceProgram = ClaimService::Program;

namespace SekaiPlatform.IntegrationTests;

/// <summary>
/// Verifies the Milestone 2 claiming data model, internal service skeleton, and API proxy wiring.
/// </summary>
[Collection(IntegrationTestCollection.Name)]
public sealed class ClaimingSkeletonTests
{
    private readonly IntegrationTestDatabaseFixture fixture;

    /// <summary>
    /// Creates tests backed by the shared migrated integration database.
    /// </summary>
    public ClaimingSkeletonTests(IntegrationTestDatabaseFixture fixture)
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
            Description = "Milestone 2 schema test",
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
    /// Verifies Claim Service internal endpoints enforce token actor/scope and expose skeleton responses.
    /// </summary>
    [Fact]
    public async Task ClaimServiceInternalEndpoints_RequireInternalTokenAndReturnSkeletonResponses()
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

        using var tasks = await SendClaimInternalAsync(
            client,
            "/internal/claiming/tasks",
            SekaiInternalAuthDefaults.ClaimTasksReadScope,
            userContext);
        Assert.Equal(HttpStatusCode.NotImplemented, tasks.StatusCode);
        await AssertStandardErrorAsync(tasks);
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

        using var normalAdmin = await SendWithBearerAsync(
            client,
            HttpMethod.Post,
            "/api/claiming/admin/tasks",
            login.Token,
            "{}");
        Assert.Equal(HttpStatusCode.Forbidden, normalAdmin.StatusCode);
        Assert.Single(claimHandler.Requests);

        var adminLogin = await LoginAsync(
            client,
            IntegrationTestDatabaseFixture.TenantAdminQqId,
            IntegrationTestDatabaseFixture.TenantAdminPassword);
        using var adminAudit = await SendWithBearerAsync(
            client,
            HttpMethod.Get,
            "/api/claiming/admin/attempts?result=succeeded",
            adminLogin.Token);
        Assert.Equal(HttpStatusCode.NotImplemented, adminAudit.StatusCode);
        Assert.Equal(
            "/internal/claiming/admin/attempts",
            claimHandler.Requests.Last().Path);
        AssertClaimToken(
            claimHandler.Requests.Last().Token,
            SekaiInternalAuthDefaults.ClaimAttemptsAuditReadScope,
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
        Assert.Equal(2, claimHandler.Requests.Count);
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

    private static async Task<HttpResponseMessage> SendClaimInternalAsync(
        HttpClient client,
        string path,
        string scope,
        UserContext userContext)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            IntegrationTestInternalAuth.Issue(
                SekaiInternalAuthDefaults.ApiServiceActor,
                SekaiInternalAuthDefaults.ClaimServiceActor,
                scope,
                userContext.UserId,
                userContext.TenantId));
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
        return new LoginResult(
            json.RootElement.GetProperty("access_token").GetString()!,
            json.RootElement.GetProperty("user").GetProperty("id").GetInt64(),
            json.RootElement.GetProperty("current_tenant").GetProperty("id").GetInt64());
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
    private sealed class ClaimServiceFactory(string connectionString) : WebApplicationFactory<ClaimServiceProgram>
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
                configuration.AddInMemoryCollection(values);
            });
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
    /// Captures API Service calls to Claim Service and returns Milestone 2 skeleton responses.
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

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotImplemented)
            {
                Content = new StringContent(
                    """{"msg":"抢活业务接口尚未实现。","trace_id":"test-trace"}""",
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

    private sealed record CapturedRequest(string Method, string Path, string Query, string? Token, string? ClientIp);
}
