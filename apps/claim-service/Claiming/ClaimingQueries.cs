using System.Globalization;
using SekaiPlatform.Database;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Reads and validates claiming query parameters from HTTP requests.
/// </summary>
internal static class ClaimingQueryReader
{
    private const int DefaultPage = 1;
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 100;
    private const int MaxResultWindow = 10_000;
    private static readonly string[] AllowedTaskStatuses =
    [
        ClaimTaskStatuses.Draft,
        ClaimTaskStatuses.Published,
        ClaimTaskStatuses.Cancelled
    ];
    private static readonly string[] AllowedAttemptResults =
    [
        ClaimAttemptResults.Pending,
        ClaimAttemptResults.Succeeded,
        ClaimAttemptResults.NoAvailableRole,
        ClaimAttemptResults.NotUnlocked,
        ClaimAttemptResults.CaptchaFailed,
        ClaimAttemptResults.Cancelled,
        ClaimAttemptResults.Forbidden,
        ClaimAttemptResults.InvalidRequest
    ];

    /// <summary>
    /// Reads a claiming task list query from the current request.
    /// </summary>
    public static bool TryReadTaskListQuery(
        HttpContext httpContext,
        out ClaimTaskListQuery query,
        out string error)
    {
        query = ClaimTaskListQuery.Empty;
        error = string.Empty;
        if (!TryReadBool(httpContext, "include_demo", false, out var includeDemo)
            || !TryReadPagination(httpContext, out var pagination))
        {
            error = "查询参数无效。";
            return false;
        }

        var status = ReadOptionalQuery(httpContext, "status");
        if (status is not null && !AllowedTaskStatuses.Contains(status, StringComparer.Ordinal))
        {
            error = "任务状态无效。";
            return false;
        }

        var roleKey = ReadOptionalQuery(httpContext, "role_key");
        if (roleKey is not null && !ClaimRoleCatalog.IsValidRoleKey(roleKey))
        {
            error = "职能键无效。";
            return false;
        }

        query = new ClaimTaskListQuery(includeDemo, roleKey, status, pagination);
        return true;
    }

    /// <summary>
    /// Reads a current-user assignment list query from the current request.
    /// </summary>
    public static bool TryReadMyAssignmentsQuery(
        HttpContext httpContext,
        out MyClaimAssignmentsQuery query)
    {
        if (!TryReadPagination(httpContext, out var pagination))
        {
            query = MyClaimAssignmentsQuery.Empty;
            return false;
        }

        query = new MyClaimAssignmentsQuery(pagination);
        return true;
    }

    /// <summary>
    /// Reads a tenant-wide claim attempt list query from the current request.
    /// </summary>
    public static bool TryReadAttemptListQuery(
        HttpContext httpContext,
        out ClaimAttemptListQuery query,
        out string error)
    {
        query = ClaimAttemptListQuery.Empty;
        error = string.Empty;
        if (!TryReadPagination(httpContext, out var pagination))
        {
            error = "分页参数无效。";
            return false;
        }

        if (!TryReadOptionalPositiveLong(httpContext, "task_id", out var taskId)
            || !TryReadOptionalPositiveLong(httpContext, "user_id", out var userId))
        {
            error = "查询参数无效。";
            return false;
        }

        var result = ReadOptionalQuery(httpContext, "result");
        if (result is not null && !AllowedAttemptResults.Contains(result, StringComparer.Ordinal))
        {
            error = "抢活结果无效。";
            return false;
        }

        query = new ClaimAttemptListQuery(taskId, userId, result, pagination);
        return true;
    }

    private static bool TryReadPagination(HttpContext httpContext, out ClaimPagination pagination)
    {
        if (!TryReadPositiveInt(httpContext, "page", DefaultPage, out var page)
            || !TryReadPositiveInt(httpContext, "page_size", DefaultPageSize, out var pageSize))
        {
            pagination = new ClaimPagination(DefaultPage, DefaultPageSize);
            return false;
        }

        pagination = new ClaimPagination(page, pageSize);
        return pageSize <= MaxPageSize
            && ((long)page - 1) * pageSize + pageSize <= MaxResultWindow;
    }

    private static bool TryReadBool(
        HttpContext httpContext,
        string name,
        bool defaultValue,
        out bool value)
    {
        var raw = httpContext.Request.Query[name].ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = defaultValue;
            return true;
        }

        return bool.TryParse(raw, out value);
    }

    private static bool TryReadPositiveInt(
        HttpContext httpContext,
        string name,
        int defaultValue,
        out int value)
    {
        var raw = httpContext.Request.Query[name].ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = defaultValue;
            return true;
        }

        return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value > 0;
    }

    private static bool TryReadOptionalPositiveLong(
        HttpContext httpContext,
        string name,
        out long? value)
    {
        var raw = httpContext.Request.Query[name].ToString();
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = null;
            return true;
        }

        if (long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            && parsed > 0)
        {
            value = parsed;
            return true;
        }

        value = null;
        return false;
    }

    private static string? ReadOptionalQuery(HttpContext httpContext, string name)
    {
        var raw = httpContext.Request.Query[name].ToString().Trim();
        return string.IsNullOrWhiteSpace(raw) ? null : raw;
    }
}

/// <summary>
/// Validated query parameters for claiming task list reads.
/// </summary>
internal sealed record ClaimTaskListQuery(
    bool IncludeDemo,
    string? RoleKey,
    string? Status,
    ClaimPagination Pagination)
{
    /// <summary>
    /// Empty query used when validation fails before a real query is available.
    /// </summary>
    public static readonly ClaimTaskListQuery Empty = new(false, null, null, ClaimPagination.Default);
}

/// <summary>
/// Validated query parameters for current-user assignment list reads.
/// </summary>
internal sealed record MyClaimAssignmentsQuery(ClaimPagination Pagination)
{
    /// <summary>
    /// Empty query used when validation fails before a real query is available.
    /// </summary>
    public static readonly MyClaimAssignmentsQuery Empty = new(ClaimPagination.Default);
}

/// <summary>
/// Validated query parameters for tenant-wide claim attempt reads.
/// </summary>
internal sealed record ClaimAttemptListQuery(
    long? TaskId,
    long? UserId,
    string? Result,
    ClaimPagination Pagination)
{
    /// <summary>
    /// Empty query used when validation fails before a real query is available.
    /// </summary>
    public static readonly ClaimAttemptListQuery Empty = new(null, null, null, ClaimPagination.Default);
}

/// <summary>
/// Validated pagination values and derived row offset.
/// </summary>
internal sealed record ClaimPagination(int Page, int PageSize)
{
    /// <summary>
    /// Default claiming pagination.
    /// </summary>
    public static readonly ClaimPagination Default = new(1, 20);

    /// <summary>
    /// Gets the zero-based offset used in database queries.
    /// </summary>
    public int Offset => (Page - 1) * PageSize;
}
