using System.Text.Json;
using System.Text.Json.Serialization;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Request used by tenant administrators to create a normal claiming task.
/// </summary>
internal sealed record ClaimTaskCreateRequest(
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("word_count")] int? WordCount,
    [property: JsonPropertyName("deadline_at")] DateTimeOffset? DeadlineAt,
    [property: JsonPropertyName("unlock_at")] DateTimeOffset? UnlockAt,
    [property: JsonPropertyName("role_keys")] IReadOnlyList<string>? RoleKeys)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Reads a create request body and returns null when the JSON payload is invalid.
    /// </summary>
    /// <param name="body">The request body stream.</param>
    /// <param name="cancellationToken">Token used to abort request parsing.</param>
    /// <returns>The parsed create request, or null when parsing fails.</returns>
    public static async Task<ClaimTaskCreateRequest?> ReadAsync(
        Stream body,
        CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<ClaimTaskCreateRequest>(
                body,
                SerializerOptions,
                cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Request used by tenant administrators to partially update a draft claiming task.
/// </summary>
internal sealed class ClaimTaskUpdateRequest
{
    /// <summary>
    /// Gets whether the title field was present in the PATCH body.
    /// </summary>
    public bool HasTitle { get; private set; }

    /// <summary>
    /// Gets the requested title value.
    /// </summary>
    public string? Title { get; private set; }

    /// <summary>
    /// Gets whether the description field was present in the PATCH body.
    /// </summary>
    public bool HasDescription { get; private set; }

    /// <summary>
    /// Gets the requested description value; null clears the description.
    /// </summary>
    public string? Description { get; private set; }

    /// <summary>
    /// Gets whether the word_count field was present in the PATCH body.
    /// </summary>
    public bool HasWordCount { get; private set; }

    /// <summary>
    /// Gets the requested word count value; null clears the word count.
    /// </summary>
    public int? WordCount { get; private set; }

    /// <summary>
    /// Gets whether the deadline_at field was present in the PATCH body.
    /// </summary>
    public bool HasDeadlineAt { get; private set; }

    /// <summary>
    /// Gets the requested deadline; null clears the deadline.
    /// </summary>
    public DateTimeOffset? DeadlineAt { get; private set; }

    /// <summary>
    /// Gets whether the unlock_at field was present in the PATCH body.
    /// </summary>
    public bool HasUnlockAt { get; private set; }

    /// <summary>
    /// Gets the requested unlock time.
    /// </summary>
    public DateTimeOffset? UnlockAt { get; private set; }

    /// <summary>
    /// Gets whether the role_keys field was present in the PATCH body.
    /// </summary>
    public bool HasRoleKeys { get; private set; }

    /// <summary>
    /// Gets the requested complete role key set.
    /// </summary>
    public IReadOnlyList<string>? RoleKeys { get; private set; }

    /// <summary>
    /// Gets whether the body contains at least one supported patch field.
    /// </summary>
    public bool HasAnyField =>
        HasTitle || HasDescription || HasWordCount || HasDeadlineAt || HasUnlockAt || HasRoleKeys;

    /// <summary>
    /// Reads a PATCH request body while retaining field presence for nullable task fields.
    /// </summary>
    /// <param name="body">The request body stream.</param>
    /// <param name="cancellationToken">Token used to abort request parsing.</param>
    /// <returns>The parsed update request, or null when the JSON body is invalid.</returns>
    public static async Task<ClaimTaskUpdateRequest?> ReadAsync(
        Stream body,
        CancellationToken cancellationToken)
    {
        JsonDocument document;
        try
        {
            document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var request = new ClaimTaskUpdateRequest();
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!request.ReadProperty(property))
                {
                    return null;
                }
            }

            return request;
        }
    }

    private bool ReadProperty(JsonProperty property)
    {
        return property.Name switch
        {
            "title" => ReadNullableString(property.Value, value =>
            {
                HasTitle = true;
                Title = value;
            }),
            "description" => ReadNullableString(property.Value, value =>
            {
                HasDescription = true;
                Description = value;
            }),
            "word_count" => ReadNullableInt(property.Value, value =>
            {
                HasWordCount = true;
                WordCount = value;
            }),
            "deadline_at" => ReadNullableDateTimeOffset(property.Value, value =>
            {
                HasDeadlineAt = true;
                DeadlineAt = value;
            }),
            "unlock_at" => ReadNullableDateTimeOffset(property.Value, value =>
            {
                HasUnlockAt = true;
                UnlockAt = value;
            }),
            "role_keys" => ReadRoleKeys(property.Value),
            _ => true
        };
    }

    private bool ReadRoleKeys(JsonElement value)
    {
        HasRoleKeys = true;
        if (value.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var roleKeys = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            roleKeys.Add(item.GetString() ?? string.Empty);
        }

        RoleKeys = roleKeys;
        return true;
    }

    private static bool ReadNullableString(JsonElement value, Action<string?> set)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            set(null);
            return true;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        set(value.GetString());
        return true;
    }

    private static bool ReadNullableInt(JsonElement value, Action<int?> set)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            set(null);
            return true;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var parsed))
        {
            return false;
        }

        set(parsed);
        return true;
    }

    private static bool ReadNullableDateTimeOffset(JsonElement value, Action<DateTimeOffset?> set)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            set(null);
            return true;
        }

        if (value.ValueKind != JsonValueKind.String
            || !DateTimeOffset.TryParse(value.GetString(), out var parsed))
        {
            return false;
        }

        set(parsed);
        return true;
    }
}

/// <summary>
/// Request used by a tenant member to claim one role slot by preference order.
/// </summary>
internal sealed record ClaimSubmitRequest(
    [property: JsonPropertyName("captcha_verify_param")] string? CaptchaVerifyParam,
    [property: JsonPropertyName("role_choices")] IReadOnlyList<ClaimSubmitRoleChoiceRequest>? RoleChoices,
    [property: JsonPropertyName("client_time_offset_ms")] long? ClientTimeOffsetMs)
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Reads a claim submission request body and returns null when JSON parsing fails.
    /// </summary>
    public static async Task<ClaimSubmitRequest?> ReadAsync(
        Stream body,
        CancellationToken cancellationToken)
    {
        try
        {
            return await JsonSerializer.DeserializeAsync<ClaimSubmitRequest>(
                body,
                SerializerOptions,
                cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Request item describing one role slot preference in a claim submission.
/// </summary>
internal sealed record ClaimSubmitRoleChoiceRequest(
    [property: JsonPropertyName("task_role_id")] long TaskRoleId,
    [property: JsonPropertyName("preference_order")] int PreferenceOrder);

/// <summary>
/// Response returned by the claim submission endpoint after queue decision or timeout.
/// </summary>
internal sealed record ClaimSubmitResponse(
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("task_id")] long TaskId,
    [property: JsonPropertyName("attempt_id")] long AttemptId,
    [property: JsonPropertyName("assigned_task_role_id")] long? AssignedTaskRoleId,
    [property: JsonPropertyName("assignment_id")] long? AssignmentId,
    [property: JsonPropertyName("server_time")] DateTimeOffset ServerTime);

/// <summary>
/// Paginated response for claiming task list queries.
/// </summary>
internal sealed record ClaimTaskListResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<ClaimTaskResponse> Items,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("page_size")] int PageSize);

/// <summary>
/// Response describing one claiming task and the role slots under it.
/// </summary>
internal sealed record ClaimTaskResponse(
    [property: JsonPropertyName("task_id")] long TaskId,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("word_count")] int? WordCount,
    [property: JsonPropertyName("deadline_at")] DateTimeOffset? DeadlineAt,
    [property: JsonPropertyName("unlock_at")] DateTimeOffset UnlockAt,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("is_demo")] bool IsDemo,
    [property: JsonPropertyName("roles")] IReadOnlyList<ClaimTaskRoleResponse> Roles);

/// <summary>
/// Response describing one role slot under a claiming task.
/// </summary>
internal sealed record ClaimTaskRoleResponse(
    [property: JsonPropertyName("task_role_id")] long TaskRoleId,
    [property: JsonPropertyName("role_key")] string RoleKey,
    [property: JsonPropertyName("role_label")] string RoleLabel,
    [property: JsonPropertyName("sort_order")] int SortOrder,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("assignment")] ClaimAssignmentSummaryResponse? Assignment);

/// <summary>
/// Defines role slot status values returned by claiming task read models.
/// </summary>
internal static class ClaimTaskRoleStatuses
{
    /// <summary>
    /// The task is not yet open for claiming.
    /// </summary>
    public const string NotOpen = "not_open";

    /// <summary>
    /// The role slot is open and has no active assignment.
    /// </summary>
    public const string Available = "available";

    /// <summary>
    /// The role slot has an active assignment.
    /// </summary>
    public const string Assigned = "assigned";

    /// <summary>
    /// The owning task was cancelled.
    /// </summary>
    public const string TaskCancelled = "task_cancelled";
}

/// <summary>
/// Response containing the public winner summary for one claimed role slot.
/// </summary>
internal sealed record ClaimAssignmentSummaryResponse(
    [property: JsonPropertyName("assignment_id")] long AssignmentId,
    [property: JsonPropertyName("user_id")] long UserId,
    [property: JsonPropertyName("nickname")] string Nickname,
    [property: JsonPropertyName("assigned_at")] DateTimeOffset AssignedAt);

/// <summary>
/// Paginated response for the current user's claiming assignments.
/// </summary>
internal sealed record MyClaimAssignmentListResponse(
    [property: JsonPropertyName("items")] IReadOnlyList<MyClaimAssignmentResponse> Items,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("page_size")] int PageSize);

/// <summary>
/// Response describing one role slot won by the current user.
/// </summary>
internal sealed record MyClaimAssignmentResponse(
    [property: JsonPropertyName("assignment_id")] long AssignmentId,
    [property: JsonPropertyName("task_id")] long TaskId,
    [property: JsonPropertyName("task_title")] string TaskTitle,
    [property: JsonPropertyName("task_role_id")] long TaskRoleId,
    [property: JsonPropertyName("role_key")] string RoleKey,
    [property: JsonPropertyName("role_label")] string RoleLabel,
    [property: JsonPropertyName("assigned_at")] DateTimeOffset AssignedAt);

/// <summary>
/// Response containing Claim Service time for frontend countdown calibration.
/// </summary>
internal sealed record ClaimServerTimeResponse(
    [property: JsonPropertyName("server_time")] DateTimeOffset ServerTime);

/// <summary>
/// Response containing public Aliyun captcha settings for frontend initialization.
/// </summary>
internal sealed record ClaimCaptchaConfigResponse(
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("prefix")] string Prefix,
    [property: JsonPropertyName("scene_id")] string SceneId,
    [property: JsonPropertyName("script_url")] string ScriptUrl,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("encrypted_scene_id")] string? EncryptedSceneId,
    [property: JsonPropertyName("encrypted_scene_id_expires_at")] DateTimeOffset? EncryptedSceneIdExpiresAt);

/// <summary>
/// Paginated response for public or administrator claim attempt reads.
/// </summary>
internal sealed record ClaimAttemptListResponse<TItem>(
    [property: JsonPropertyName("items")] IReadOnlyList<TItem> Items,
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("page")] int Page,
    [property: JsonPropertyName("page_size")] int PageSize);

/// <summary>
/// Public response describing one submitted claim attempt for tenant-wide replay.
/// </summary>
internal sealed record ClaimAttemptResponse(
    [property: JsonPropertyName("attempt_id")] long AttemptId,
    [property: JsonPropertyName("task_id")] long TaskId,
    [property: JsonPropertyName("task_title")] string TaskTitle,
    [property: JsonPropertyName("user")] ClaimAttemptUserResponse User,
    [property: JsonPropertyName("arrival_sequence")] long ArrivalSequence,
    [property: JsonPropertyName("received_at")] DateTimeOffset ReceivedAt,
    [property: JsonPropertyName("decided_at")] DateTimeOffset? DecidedAt,
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("assigned_task_role_id")] long? AssignedTaskRoleId,
    [property: JsonPropertyName("assigned_role_label")] string? AssignedRoleLabel,
    [property: JsonPropertyName("role_choices")] IReadOnlyList<ClaimAttemptChoiceResponse> RoleChoices);

/// <summary>
/// Administrator response with audit-only fields appended to the public attempt replay shape.
/// </summary>
internal sealed record ClaimAttemptAuditResponse(
    [property: JsonPropertyName("attempt_id")] long AttemptId,
    [property: JsonPropertyName("task_id")] long TaskId,
    [property: JsonPropertyName("task_title")] string TaskTitle,
    [property: JsonPropertyName("user")] ClaimAttemptUserResponse User,
    [property: JsonPropertyName("arrival_sequence")] long ArrivalSequence,
    [property: JsonPropertyName("received_at")] DateTimeOffset ReceivedAt,
    [property: JsonPropertyName("decided_at")] DateTimeOffset? DecidedAt,
    [property: JsonPropertyName("result")] string Result,
    [property: JsonPropertyName("assigned_task_role_id")] long? AssignedTaskRoleId,
    [property: JsonPropertyName("assigned_role_label")] string? AssignedRoleLabel,
    [property: JsonPropertyName("role_choices")] IReadOnlyList<ClaimAttemptChoiceResponse> RoleChoices,
    [property: JsonPropertyName("client_ip")] string? ClientIp,
    [property: JsonPropertyName("trace_id")] string? TraceId,
    [property: JsonPropertyName("captcha_request_id")] string? CaptchaRequestId,
    [property: JsonPropertyName("captcha_code")] string? CaptchaCode,
    [property: JsonPropertyName("captcha_verify_code")] string? CaptchaVerifyCode,
    [property: JsonPropertyName("captcha_certify_id")] string? CaptchaCertifyId,
    [property: JsonPropertyName("diagnostic_summary")] string? DiagnosticSummary);

/// <summary>
/// Public user summary embedded in claim attempt responses.
/// </summary>
internal sealed record ClaimAttemptUserResponse(
    [property: JsonPropertyName("user_id")] long UserId,
    [property: JsonPropertyName("nickname")] string Nickname);

/// <summary>
/// Response item describing one role preference and the decision made for it.
/// </summary>
internal sealed record ClaimAttemptChoiceResponse(
    [property: JsonPropertyName("task_role_id")] long TaskRoleId,
    [property: JsonPropertyName("role_key")] string RoleKey,
    [property: JsonPropertyName("role_label")] string RoleLabel,
    [property: JsonPropertyName("preference_order")] int PreferenceOrder,
    [property: JsonPropertyName("result")] string Result);
