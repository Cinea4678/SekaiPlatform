using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Context;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Handles tenant-scoped claiming task reads, administration mutations, Demo provisioning, and assignment projections.
/// </summary>
internal sealed class ClaimingTaskApplicationService(
    SekaiPlatformDbContext dbContext,
    ICurrentRequestContextAccessor contextAccessor)
{
    private const int DemoAdvisoryLockNamespace = 0x434C4D44;

    /// <summary>
    /// Lists claiming tasks visible to the current tenant member.
    /// </summary>
    public async Task<IResult> ListTasksAsync(
        ClaimTaskListQuery listQuery,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        var access = await GetCurrentAccessAsync(requestContext, cancellationToken);
        if (access == ClaimTenantAccess.None || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        if (listQuery.IncludeDemo)
        {
            await EnsureRollingDemoTaskAsync(requestContext.TenantId.Value, cancellationToken);
        }

        var taskQuery = dbContext.ClaimTasks
            .AsNoTracking()
            .Where(task => task.TenantId == requestContext.TenantId.Value && task.DeletedAt == null);

        if (access != ClaimTenantAccess.Admin)
        {
            taskQuery = taskQuery.Where(task => task.Status == ClaimTaskStatuses.Published);
        }

        if (!listQuery.IncludeDemo)
        {
            taskQuery = taskQuery.Where(task => !task.IsDemo);
        }

        if (listQuery.Status is not null)
        {
            taskQuery = taskQuery.Where(task => task.Status == listQuery.Status);
        }

        if (listQuery.RoleKey is not null)
        {
            taskQuery = taskQuery.Where(task => dbContext.ClaimTaskRoles.Any(role =>
                role.TenantId == requestContext.TenantId.Value
                && role.TaskId == task.Id
                && role.RoleKey == listQuery.RoleKey));
        }

        var total = await taskQuery.CountAsync(cancellationToken);
        var tasks = await taskQuery
            .OrderByDescending(task => task.UnlockAt)
            .ThenByDescending(task => task.Id)
            .Skip(listQuery.Pagination.Offset)
            .Take(listQuery.Pagination.PageSize)
            .ToArrayAsync(cancellationToken);
        var items = await BuildTaskResponsesAsync(tasks, cancellationToken);

        return Results.Json(new ClaimTaskListResponse(
            items,
            total,
            listQuery.Pagination.Page,
            listQuery.Pagination.PageSize));
    }

    /// <summary>
    /// Reads one claiming task visible to the current tenant member.
    /// </summary>
    public async Task<IResult> GetTaskAsync(long claimTaskId, CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        var access = await GetCurrentAccessAsync(requestContext, cancellationToken);
        if (access == ClaimTenantAccess.None || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        await ClaimDemoMaintenance.SoftDeleteExpiredDemoTasksAsync(
            dbContext,
            DateTimeOffset.UtcNow,
            requestContext.TenantId.Value,
            cancellationToken);

        var query = dbContext.ClaimTasks
            .AsNoTracking()
            .Where(task =>
                task.Id == claimTaskId
                && task.TenantId == requestContext.TenantId.Value
                && task.DeletedAt == null);

        if (access != ClaimTenantAccess.Admin)
        {
            query = query.Where(task => task.Status == ClaimTaskStatuses.Published);
        }

        var task = await query.SingleOrDefaultAsync(cancellationToken);
        if (task is null)
        {
            return NotFound();
        }

        var items = await BuildTaskResponsesAsync([task], cancellationToken);
        return Results.Json(items.Single());
    }

    /// <summary>
    /// Creates a draft normal claiming task for the current tenant.
    /// </summary>
    public async Task<IResult> CreateTaskAsync(
        ClaimTaskCreateRequest? request,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        if (!await EnsureCurrentAdminAsync(requestContext, cancellationToken)
            || requestContext.TenantId is null
            || requestContext.UserId is null)
        {
            return Forbidden();
        }

        if (!TryValidateCreateRequest(request, out var input, out var validationError))
        {
            return BadRequest(validationError);
        }

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var task = new ClaimTask
        {
            TenantId = requestContext.TenantId.Value,
            Title = input.Title,
            Description = input.Description,
            WordCount = input.WordCount,
            DeadlineAt = input.DeadlineAt,
            UnlockAt = input.UnlockAt,
            Status = ClaimTaskStatuses.Draft,
            IsDemo = false,
            CreatedBy = requestContext.UserId.Value,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTasks.Add(task);
        await dbContext.SaveChangesAsync(cancellationToken);

        AddTaskRoles(task.Id, task.TenantId, input.Roles, now);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var items = await BuildTaskResponsesAsync([task], cancellationToken);
        return Results.Json(items.Single(), statusCode: StatusCodes.Status201Created);
    }

    /// <summary>
    /// Updates editable fields on a draft normal claiming task.
    /// </summary>
    public async Task<IResult> UpdateTaskAsync(
        long claimTaskId,
        ClaimTaskUpdateRequest? request,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        if (!await EnsureCurrentAdminAsync(requestContext, cancellationToken)
            || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        if (!TryValidateUpdateRequest(request, out var input, out var validationError))
        {
            return BadRequest(validationError);
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ClaimingAdvisoryLocks.AcquireTaskLockAsync(
            dbContext,
            requestContext.TenantId.Value,
            claimTaskId,
            cancellationToken);

        var task = await FindAdminTaskAsync(claimTaskId, requestContext.TenantId.Value, cancellationToken);
        if (task is null)
        {
            return NotFound();
        }

        if (task.IsDemo)
        {
            return Conflict("Demo 任务不可编辑。");
        }

        if (task.Status != ClaimTaskStatuses.Draft)
        {
            return Conflict("只有草稿任务可以编辑。");
        }

        var now = DateTimeOffset.UtcNow;
        task.Title = input.HasTitle ? input.Title! : task.Title;
        if (input.HasDescription)
        {
            task.Description = input.Description;
        }

        if (input.HasWordCount)
        {
            task.WordCount = input.WordCount;
        }

        if (input.HasDeadlineAt)
        {
            task.DeadlineAt = input.DeadlineAt;
        }

        if (input.HasUnlockAt)
        {
            task.UnlockAt = input.UnlockAt!.Value;
        }

        task.UpdatedAt = now;

        if (input.Roles is not null)
        {
            var roleUpdate = await ReplaceTaskRolesAsync(task, input.Roles, now, cancellationToken);
            if (roleUpdate is not null)
            {
                return roleUpdate;
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var items = await BuildTaskResponsesAsync([task], cancellationToken);
        return Results.Json(items.Single());
    }

    /// <summary>
    /// Publishes a draft normal claiming task.
    /// </summary>
    public async Task<IResult> PublishTaskAsync(long claimTaskId, CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        if (!await EnsureCurrentAdminAsync(requestContext, cancellationToken)
            || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ClaimingAdvisoryLocks.AcquireTaskLockAsync(
            dbContext,
            requestContext.TenantId.Value,
            claimTaskId,
            cancellationToken);

        var task = await FindAdminTaskAsync(claimTaskId, requestContext.TenantId.Value, cancellationToken);
        if (task is null)
        {
            return NotFound();
        }

        if (task.IsDemo)
        {
            return Conflict("Demo 任务不可发布。");
        }

        if (task.Status != ClaimTaskStatuses.Draft)
        {
            return Conflict("只有草稿任务可以发布。");
        }

        task.Status = ClaimTaskStatuses.Published;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var items = await BuildTaskResponsesAsync([task], cancellationToken);
        return Results.Json(items.Single());
    }

    /// <summary>
    /// Cancels a draft or published normal claiming task while keeping existing results intact.
    /// </summary>
    public async Task<IResult> CancelTaskAsync(long claimTaskId, CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        if (!await EnsureCurrentAdminAsync(requestContext, cancellationToken)
            || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await ClaimingAdvisoryLocks.AcquireTaskLockAsync(
            dbContext,
            requestContext.TenantId.Value,
            claimTaskId,
            cancellationToken);

        var task = await FindAdminTaskAsync(claimTaskId, requestContext.TenantId.Value, cancellationToken);
        if (task is null)
        {
            return NotFound();
        }

        if (task.IsDemo)
        {
            return Conflict("Demo 任务不可取消。");
        }

        if (task.Status is not (ClaimTaskStatuses.Draft or ClaimTaskStatuses.Published))
        {
            return Conflict("当前任务状态不允许取消。");
        }

        task.Status = ClaimTaskStatuses.Cancelled;
        task.UpdatedAt = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var items = await BuildTaskResponsesAsync([task], cancellationToken);
        return Results.Json(items.Single());
    }

    /// <summary>
    /// Lists active claiming assignments won by the current user in the selected tenant.
    /// </summary>
    public async Task<IResult> ListMyAssignmentsAsync(
        MyClaimAssignmentsQuery assignmentsQuery,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        var access = await GetCurrentAccessAsync(requestContext, cancellationToken);
        if (access == ClaimTenantAccess.None || requestContext.TenantId is null || requestContext.UserId is null)
        {
            return Forbidden();
        }

        var assignmentRows =
            from assignment in dbContext.ClaimAssignments.AsNoTracking()
            join task in dbContext.ClaimTasks.AsNoTracking() on
                new { assignment.TaskId, assignment.TenantId } equals new { TaskId = task.Id, task.TenantId }
            join role in dbContext.ClaimTaskRoles.AsNoTracking() on
                new { assignment.TaskRoleId, assignment.TaskId, assignment.TenantId } equals
                new { TaskRoleId = role.Id, role.TaskId, role.TenantId }
            where assignment.TenantId == requestContext.TenantId.Value
                && assignment.UserId == requestContext.UserId.Value
                && assignment.Status == ClaimAssignmentStatuses.Active
                && task.DeletedAt == null
            orderby assignment.AssignedAt descending, assignment.Id descending
            select new MyClaimAssignmentResponse(
                assignment.Id,
                task.Id,
                task.Title,
                role.Id,
                role.RoleKey,
                role.RoleLabel,
                assignment.AssignedAt);

        var total = await assignmentRows.CountAsync(cancellationToken);
        var items = await assignmentRows
            .Skip(assignmentsQuery.Pagination.Offset)
            .Take(assignmentsQuery.Pagination.PageSize)
            .ToArrayAsync(cancellationToken);

        return Results.Json(new MyClaimAssignmentListResponse(
            items,
            total,
            assignmentsQuery.Pagination.Page,
            assignmentsQuery.Pagination.PageSize));
    }

    private async Task<ClaimTask?> FindAdminTaskAsync(
        long claimTaskId,
        long tenantId,
        CancellationToken cancellationToken)
    {
        return await dbContext.ClaimTasks
            .SingleOrDefaultAsync(task =>
                task.Id == claimTaskId
                && task.TenantId == tenantId
                && task.DeletedAt == null,
                cancellationToken);
    }

    private async Task<IReadOnlyList<ClaimTaskResponse>> BuildTaskResponsesAsync(
        IReadOnlyList<ClaimTask> tasks,
        CancellationToken cancellationToken)
    {
        if (tasks.Count == 0)
        {
            return [];
        }

        var now = DateTimeOffset.UtcNow;
        var taskIds = tasks.Select(task => task.Id).ToArray();
        var roles = await dbContext.ClaimTaskRoles
            .AsNoTracking()
            .Where(role => taskIds.Contains(role.TaskId))
            .OrderBy(role => role.SortOrder)
            .ThenBy(role => role.Id)
            .ToArrayAsync(cancellationToken);
        var assignments = await LoadActiveAssignmentSummariesAsync(taskIds, cancellationToken);

        var rolesByTask = roles
            .GroupBy(role => role.TaskId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        return tasks
            .Select(task => new ClaimTaskResponse(
                task.Id,
                task.Title,
                task.Description,
                task.WordCount,
                task.DeadlineAt,
                task.UnlockAt,
                task.Status,
                task.IsDemo,
                BuildRoleResponses(
                    task,
                    rolesByTask.GetValueOrDefault(task.Id) ?? [],
                    assignments,
                    now)))
            .ToArray();
    }

    private static IReadOnlyList<ClaimTaskRoleResponse> BuildRoleResponses(
        ClaimTask task,
        IReadOnlyList<ClaimTaskRole> roles,
        IReadOnlyDictionary<long, ClaimAssignmentSummaryResponse> assignments,
        DateTimeOffset now)
    {
        return roles
            .Select(role =>
            {
                assignments.TryGetValue(role.Id, out var assignment);
                return new ClaimTaskRoleResponse(
                    role.Id,
                    role.RoleKey,
                    role.RoleLabel,
                    role.SortOrder,
                    ResolveRoleStatus(task, assignment, now),
                    assignment);
            })
            .ToArray();
    }

    private async Task<IReadOnlyDictionary<long, ClaimAssignmentSummaryResponse>> LoadActiveAssignmentSummariesAsync(
        long[] taskIds,
        CancellationToken cancellationToken)
    {
        var rows = await (
                from assignment in dbContext.ClaimAssignments.AsNoTracking()
                join user in dbContext.Users.AsNoTracking() on assignment.UserId equals user.Id
                where taskIds.Contains(assignment.TaskId)
                    && assignment.Status == ClaimAssignmentStatuses.Active
                select new
                {
                    assignment.TaskRoleId,
                    assignment.Id,
                    assignment.UserId,
                    user.DisplayName,
                    user.QqId,
                    assignment.AssignedAt
                })
            .ToArrayAsync(cancellationToken);

        return rows
            .GroupBy(row => row.TaskRoleId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var row = group.First();
                    return new ClaimAssignmentSummaryResponse(
                        row.Id,
                        row.UserId,
                        row.DisplayName ?? row.QqId ?? row.UserId.ToString(CultureInfo.InvariantCulture),
                        row.AssignedAt);
                });
    }

    private static string ResolveRoleStatus(
        ClaimTask task,
        ClaimAssignmentSummaryResponse? assignment,
        DateTimeOffset now)
    {
        if (task.Status == ClaimTaskStatuses.Cancelled)
        {
            return ClaimTaskRoleStatuses.TaskCancelled;
        }

        if (assignment is not null)
        {
            return ClaimTaskRoleStatuses.Assigned;
        }

        return task.Status == ClaimTaskStatuses.Published && task.UnlockAt <= now
            ? ClaimTaskRoleStatuses.Available
            : ClaimTaskRoleStatuses.NotOpen;
    }

    private async Task EnsureRollingDemoTaskAsync(long tenantId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await AcquireDemoLockAsync(tenantId, cancellationToken);

        await ClaimDemoMaintenance.SoftDeleteExpiredDemoTasksAsync(dbContext, now, tenantId, cancellationToken);

        var nextUnlockAt = ClaimDemoMaintenance.GetNextUnlockAt(now);
        var hasUpcomingDemo = await dbContext.ClaimTasks.AnyAsync(
            task =>
                task.TenantId == tenantId
                && task.IsDemo
                && task.Status == ClaimTaskStatuses.Published
                && task.UnlockAt > now
                && task.UnlockAt <= now.Add(ClaimDemoMaintenance.RollInterval)
                && task.DeletedAt == null,
            cancellationToken);
        if (hasUpcomingDemo)
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var task = new ClaimTask
        {
            TenantId = tenantId,
            Title = "抢活 Demo 任务",
            Description = "用于体验抢活流程的模拟任务，解锁后五分钟内可抢。",
            WordCount = 1200,
            DeadlineAt = nextUnlockAt.Add(ClaimDemoMaintenance.RetentionAfterUnlock),
            UnlockAt = nextUnlockAt,
            Status = ClaimTaskStatuses.Published,
            IsDemo = true,
            CreatedBy = null,
            CreatedAt = now,
            UpdatedAt = now
        };
        dbContext.ClaimTasks.Add(task);
        await dbContext.SaveChangesAsync(cancellationToken);

        AddTaskRoles(task.Id, tenantId, ClaimRoleCatalog.All, now);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private void AddTaskRoles(
        long taskId,
        long tenantId,
        IReadOnlyList<ClaimRoleDefinition> roles,
        DateTimeOffset now)
    {
        foreach (var role in roles)
        {
            dbContext.ClaimTaskRoles.Add(CreateTaskRoleEntity(taskId, tenantId, role, now));
        }
    }

    private async Task<IResult?> ReplaceTaskRolesAsync(
        ClaimTask task,
        IReadOnlyList<ClaimRoleDefinition> requestedRoles,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var existingRoles = await dbContext.ClaimTaskRoles
            .Where(role => role.TenantId == task.TenantId && role.TaskId == task.Id)
            .ToArrayAsync(cancellationToken);
        var requestedKeys = requestedRoles
            .Select(role => role.Key)
            .ToHashSet(StringComparer.Ordinal);
        var rolesToRemove = existingRoles
            .Where(role => !requestedKeys.Contains(role.RoleKey))
            .ToArray();

        if (rolesToRemove.Length > 0)
        {
            var roleIdsToRemove = rolesToRemove.Select(role => role.Id).ToArray();
            var hasActiveAssignment = await dbContext.ClaimAssignments.AnyAsync(
                assignment =>
                    roleIdsToRemove.Contains(assignment.TaskRoleId)
                    && assignment.Status == ClaimAssignmentStatuses.Active,
                cancellationToken);
            if (hasActiveAssignment)
            {
                return Conflict("已产生抢活结果的职能不可删除。");
            }

            dbContext.ClaimTaskRoles.RemoveRange(rolesToRemove);
        }

        foreach (var requestedRole in requestedRoles)
        {
            var existingRole = existingRoles.SingleOrDefault(role => role.RoleKey == requestedRole.Key);
            if (existingRole is null)
            {
                dbContext.ClaimTaskRoles.Add(CreateTaskRoleEntity(task.Id, task.TenantId, requestedRole, now));
            }
            else
            {
                existingRole.RoleLabel = requestedRole.Label;
                existingRole.SortOrder = requestedRole.SortOrder;
                existingRole.UpdatedAt = now;
            }
        }

        return null;
    }

    private async Task<bool> EnsureCurrentAdminAsync(
        CurrentRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        var access = await GetCurrentAccessAsync(requestContext, cancellationToken);
        return access == ClaimTenantAccess.Admin;
    }

    private async Task<ClaimTenantAccess> GetCurrentAccessAsync(
        CurrentRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        if (requestContext.UserId is null || requestContext.TenantId is null)
        {
            return ClaimTenantAccess.None;
        }

        var role = await dbContext.UserTenants
            .Where(membership =>
                membership.TenantId == requestContext.TenantId.Value
                && membership.UserId == requestContext.UserId.Value
                && membership.Status == UserTenantStatuses.Active)
            .Select(membership => membership.Role)
            .SingleOrDefaultAsync(cancellationToken);

        return role switch
        {
            UserTenantRoles.Admin or UserTenantRoles.SuperAdmin => ClaimTenantAccess.Admin,
            UserTenantRoles.Normal => ClaimTenantAccess.Member,
            _ => ClaimTenantAccess.None
        };
    }

    private static bool TryValidateCreateRequest(
        ClaimTaskCreateRequest? request,
        out ValidatedTaskInput input,
        out string error)
    {
        input = ValidatedTaskInput.Empty;
        error = string.Empty;
        if (request is null)
        {
            error = "请求体不能为空。";
            return false;
        }

        if (!TryNormalizeTitle(request.Title, out var title))
        {
            error = "任务标题无效。";
            return false;
        }

        if (request.UnlockAt is null)
        {
            error = "解锁时间不能为空。";
            return false;
        }

        if (!TryValidateWordCount(request.WordCount))
        {
            error = "字数无效。";
            return false;
        }

        if (!ClaimRoleCatalog.TrySelectRoles(request.RoleKeys, out var roles))
        {
            error = "职能选择无效。";
            return false;
        }

        input = new ValidatedTaskInput(
            title,
            NormalizeOptionalText(request.Description),
            request.WordCount,
            request.DeadlineAt,
            request.UnlockAt.Value,
            roles);
        return true;
    }

    private static bool TryValidateUpdateRequest(
        ClaimTaskUpdateRequest? request,
        out ValidatedTaskPatch input,
        out string error)
    {
        input = ValidatedTaskPatch.Empty;
        error = string.Empty;
        if (request is null)
        {
            error = "请求体无效。";
            return false;
        }

        if (!request.HasAnyField)
        {
            error = "更新字段不能为空。";
            return false;
        }

        string? title = null;
        if (request.HasTitle && !TryNormalizeTitle(request.Title, out title))
        {
            error = "任务标题无效。";
            return false;
        }

        if (request.HasUnlockAt && request.UnlockAt is null)
        {
            error = "解锁时间不能为空。";
            return false;
        }

        if (request.HasWordCount && !TryValidateWordCount(request.WordCount))
        {
            error = "字数无效。";
            return false;
        }

        IReadOnlyList<ClaimRoleDefinition>? roles = null;
        if (request.HasRoleKeys && !ClaimRoleCatalog.TrySelectRoles(request.RoleKeys, out roles))
        {
            error = "职能选择无效。";
            return false;
        }

        input = new ValidatedTaskPatch(
            request.HasTitle,
            title,
            request.HasDescription,
            NormalizeOptionalText(request.Description),
            request.HasWordCount,
            request.WordCount,
            request.HasDeadlineAt,
            request.DeadlineAt,
            request.HasUnlockAt,
            request.UnlockAt,
            roles);
        return true;
    }

    private static bool TryNormalizeTitle(string? value, out string title)
    {
        title = value?.Trim() ?? string.Empty;
        return title.Length is > 0 and <= 255;
    }

    private static string? NormalizeOptionalText(string? value)
    {
        var normalized = value?.Trim();
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private static bool TryValidateWordCount(int? wordCount)
    {
        return wordCount is null or >= 0;
    }

    private static ClaimTaskRole CreateTaskRoleEntity(
        long taskId,
        long tenantId,
        ClaimRoleDefinition role,
        DateTimeOffset now)
    {
        return new ClaimTaskRole
        {
            TenantId = tenantId,
            TaskId = taskId,
            RoleKey = role.Key,
            RoleLabel = role.Label,
            SortOrder = role.SortOrder,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private async Task AcquireDemoLockAsync(long tenantId, CancellationToken cancellationToken)
    {
        var tenantPart = ToAdvisoryLockPart(tenantId);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({DemoAdvisoryLockNamespace}, {tenantPart})",
            cancellationToken);
    }

    private static int ToAdvisoryLockPart(long value)
    {
        return unchecked((int)(value ^ (value >> 32)));
    }

    private IResult BadRequest(string message)
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status400BadRequest, message);
    }

    private IResult Forbidden()
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status403Forbidden, "无权访问。");
    }

    private IResult NotFound()
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status404NotFound, "资源不存在。");
    }

    private IResult Conflict(string message)
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status409Conflict, message);
    }

    private enum ClaimTenantAccess
    {
        None,
        Member,
        Admin
    }

    private sealed record ValidatedTaskInput(
        string Title,
        string? Description,
        int? WordCount,
        DateTimeOffset? DeadlineAt,
        DateTimeOffset UnlockAt,
        IReadOnlyList<ClaimRoleDefinition> Roles)
    {
        public static readonly ValidatedTaskInput Empty = new(
            string.Empty,
            null,
            null,
            null,
            DateTimeOffset.UnixEpoch,
            []);
    }

    private sealed record ValidatedTaskPatch(
        bool HasTitle,
        string? Title,
        bool HasDescription,
        string? Description,
        bool HasWordCount,
        int? WordCount,
        bool HasDeadlineAt,
        DateTimeOffset? DeadlineAt,
        bool HasUnlockAt,
        DateTimeOffset? UnlockAt,
        IReadOnlyList<ClaimRoleDefinition>? Roles)
    {
        public static readonly ValidatedTaskPatch Empty = new(
            false,
            null,
            false,
            null,
            false,
            null,
            false,
            null,
            false,
            null,
            null);
    }
}
