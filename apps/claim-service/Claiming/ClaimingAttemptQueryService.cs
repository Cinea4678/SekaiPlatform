using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Context;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Handles tenant-scoped public attempt replay and administrator audit reads.
/// </summary>
internal sealed class ClaimingAttemptQueryService(
    SekaiPlatformDbContext dbContext,
    ICurrentRequestContextAccessor contextAccessor)
{
    /// <summary>
    /// Lists public claim attempts visible to all active members in the current tenant.
    /// </summary>
    public async Task<IResult> ListPublicAttemptsAsync(
        ClaimAttemptListQuery query,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        var access = await GetCurrentAccessAsync(requestContext, cancellationToken);
        if (access == ClaimTenantAccess.None || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        var page = await LoadAttemptsAsync(requestContext.TenantId.Value, query, cancellationToken);
        return Results.Json(new ClaimAttemptListResponse<ClaimAttemptResponse>(
            page.Items.Select(item => item.ToPublicResponse()).ToArray(),
            page.Total,
            query.Pagination.Page,
            query.Pagination.PageSize));
    }

    /// <summary>
    /// Lists claim attempts with administrator-only audit fields for the current tenant.
    /// </summary>
    public async Task<IResult> ListAuditAttemptsAsync(
        ClaimAttemptListQuery query,
        CancellationToken cancellationToken)
    {
        var requestContext = contextAccessor.GetCurrent();
        var access = await GetCurrentAccessAsync(requestContext, cancellationToken);
        if (access != ClaimTenantAccess.Admin || requestContext.TenantId is null)
        {
            return Forbidden();
        }

        var page = await LoadAttemptsAsync(requestContext.TenantId.Value, query, cancellationToken);
        return Results.Json(new ClaimAttemptListResponse<ClaimAttemptAuditResponse>(
            page.Items.Select(item => item.ToAuditResponse()).ToArray(),
            page.Total,
            query.Pagination.Page,
            query.Pagination.PageSize));
    }

    private async Task<AttemptPage> LoadAttemptsAsync(
        long tenantId,
        ClaimAttemptListQuery query,
        CancellationToken cancellationToken)
    {
        var attemptQuery = dbContext.ClaimAttempts
            .AsNoTracking()
            .Where(attempt =>
                attempt.TenantId == tenantId
                && dbContext.ClaimTasks.Any(task =>
                    task.Id == attempt.TaskId
                    && task.TenantId == attempt.TenantId
                    && task.DeletedAt == null));

        if (query.TaskId is not null)
        {
            attemptQuery = attemptQuery.Where(attempt => attempt.TaskId == query.TaskId.Value);
        }

        if (query.UserId is not null)
        {
            attemptQuery = attemptQuery.Where(attempt => attempt.UserId == query.UserId.Value);
        }

        if (query.Result is not null)
        {
            attemptQuery = attemptQuery.Where(attempt => attempt.Result == query.Result);
        }

        var total = await attemptQuery.CountAsync(cancellationToken);
        var attempts = await attemptQuery
            .OrderByDescending(attempt => attempt.ReceivedAt)
            .ThenByDescending(attempt => attempt.Id)
            .Skip(query.Pagination.Offset)
            .Take(query.Pagination.PageSize)
            .ToArrayAsync(cancellationToken);

        var taskIds = attempts.Select(attempt => attempt.TaskId).Distinct().ToArray();
        var userIds = attempts.Select(attempt => attempt.UserId).Distinct().ToArray();
        var assignedRoleIds = attempts
            .Select(attempt => attempt.AssignedTaskRoleId)
            .OfType<long>()
            .Distinct()
            .ToArray();

        var tasks = await dbContext.ClaimTasks
            .AsNoTracking()
            .Where(task => taskIds.Contains(task.Id))
            .Select(task => new { task.Id, task.Title })
            .ToDictionaryAsync(task => task.Id, task => task.Title, cancellationToken);
        var users = await dbContext.Users
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.DisplayName, user.QqId })
            .ToDictionaryAsync(
                user => user.Id,
                user => user.DisplayName ?? user.QqId ?? user.Id.ToString(CultureInfo.InvariantCulture),
                cancellationToken);
        var assignedRoles = await dbContext.ClaimTaskRoles
            .AsNoTracking()
            .Where(role => assignedRoleIds.Contains(role.Id))
            .Select(role => new { role.Id, role.RoleLabel })
            .ToDictionaryAsync(role => role.Id, role => role.RoleLabel, cancellationToken);
        var rows = attempts
            .Select(attempt => new AttemptRow(
                attempt.Id,
                attempt.TaskId,
                tasks.GetValueOrDefault(attempt.TaskId) ?? attempt.TaskId.ToString(CultureInfo.InvariantCulture),
                attempt.UserId,
                users.GetValueOrDefault(attempt.UserId) ?? attempt.UserId.ToString(CultureInfo.InvariantCulture),
                attempt.ArrivalSequence,
                attempt.ReceivedAt,
                attempt.DecidedAt,
                attempt.Result,
                attempt.AssignedTaskRoleId,
                attempt.AssignedTaskRoleId is null
                    ? null
                    : assignedRoles.GetValueOrDefault(attempt.AssignedTaskRoleId.Value),
                attempt.ClientIp,
                attempt.TraceId,
                attempt.CaptchaRequestId,
                attempt.CaptchaCode,
                attempt.CaptchaVerifyCode,
                attempt.CaptchaCertifyId,
                attempt.Metadata))
            .ToArray();
        var choices = await LoadChoiceResponsesAsync(rows.Select(item => item.AttemptId).ToArray(), cancellationToken);
        return new AttemptPage(
            rows.Select(item => new AttemptProjection(
                item,
                choices.GetValueOrDefault(item.AttemptId) ?? [])).ToArray(),
            total);
    }

    private async Task<IReadOnlyDictionary<long, IReadOnlyList<ClaimAttemptChoiceResponse>>> LoadChoiceResponsesAsync(
        long[] attemptIds,
        CancellationToken cancellationToken)
    {
        if (attemptIds.Length == 0)
        {
            return new Dictionary<long, IReadOnlyList<ClaimAttemptChoiceResponse>>();
        }

        var rows = await (
                from choice in dbContext.ClaimAttemptChoices.AsNoTracking()
                join role in dbContext.ClaimTaskRoles.AsNoTracking() on
                    new { choice.TaskRoleId, choice.TaskId, choice.TenantId } equals
                    new { TaskRoleId = role.Id, role.TaskId, role.TenantId }
                where attemptIds.Contains(choice.AttemptId)
                orderby choice.PreferenceOrder, choice.Id
                select new
                {
                    choice.AttemptId,
                    choice.TaskRoleId,
                    role.RoleKey,
                    role.RoleLabel,
                    choice.PreferenceOrder,
                    choice.Result
                })
            .ToArrayAsync(cancellationToken);

        return rows
            .GroupBy(row => row.AttemptId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<ClaimAttemptChoiceResponse>)group
                    .Select(row => new ClaimAttemptChoiceResponse(
                        row.TaskRoleId,
                        row.RoleKey,
                        row.RoleLabel,
                        row.PreferenceOrder,
                        row.Result))
                    .ToArray());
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

    private IResult Forbidden()
    {
        return ClaimingEndpointResults.Error(contextAccessor, StatusCodes.Status403Forbidden, "无权访问。");
    }

    private sealed record AttemptPage(IReadOnlyList<AttemptProjection> Items, int Total);

    private sealed record AttemptProjection(
        AttemptRow Row,
        IReadOnlyList<ClaimAttemptChoiceResponse> RoleChoices)
    {
        public ClaimAttemptResponse ToPublicResponse()
        {
            return new ClaimAttemptResponse(
                Row.AttemptId,
                Row.TaskId,
                Row.TaskTitle,
                new ClaimAttemptUserResponse(Row.UserId, Row.Nickname),
                Row.ArrivalSequence,
                Row.ReceivedAt,
                Row.DecidedAt,
                Row.Result,
                Row.AssignedTaskRoleId,
                Row.AssignedRoleLabel,
                RoleChoices);
        }

        public ClaimAttemptAuditResponse ToAuditResponse()
        {
            return new ClaimAttemptAuditResponse(
                Row.AttemptId,
                Row.TaskId,
                Row.TaskTitle,
                new ClaimAttemptUserResponse(Row.UserId, Row.Nickname),
                Row.ArrivalSequence,
                Row.ReceivedAt,
                Row.DecidedAt,
                Row.Result,
                Row.AssignedTaskRoleId,
                Row.AssignedRoleLabel,
                RoleChoices,
                Row.ClientIp?.ToString(),
                Row.TraceId,
                Row.CaptchaRequestId,
                Row.CaptchaCode,
                Row.CaptchaVerifyCode,
                Row.CaptchaCertifyId,
                ReadDiagnosticSummary(Row.Metadata));
        }
    }

    private sealed record AttemptRow(
        long AttemptId,
        long TaskId,
        string TaskTitle,
        long UserId,
        string Nickname,
        long ArrivalSequence,
        DateTimeOffset ReceivedAt,
        DateTimeOffset? DecidedAt,
        string Result,
        long? AssignedTaskRoleId,
        string? AssignedRoleLabel,
        IPAddress? ClientIp,
        string? TraceId,
        string? CaptchaRequestId,
        string? CaptchaCode,
        string? CaptchaVerifyCode,
        string? CaptchaCertifyId,
        string? Metadata);

    private enum ClaimTenantAccess
    {
        None,
        Member,
        Admin
    }

    private static string? ReadDiagnosticSummary(string? metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(metadata);
            return document.RootElement.TryGetProperty("diagnostic_summary", out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
