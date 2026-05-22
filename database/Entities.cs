using System.Net;

namespace SekaiPlatform.Database;

/// <summary>
/// Represents a tenant that isolates users and translated assets.
/// </summary>
public sealed class Tenant
{
    /// <summary>
    /// Gets or sets the tenant primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the unique tenant display name.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional tenant avatar URL.
    /// </summary>
    public string? AvatarUrl { get; set; }

    /// <summary>
    /// Gets the user memberships scoped to this tenant.
    /// </summary>
    public ICollection<UserTenant> UserTenants { get; } = [];

    /// <summary>
    /// Gets the translation versions owned by this tenant.
    /// </summary>
    public ICollection<TranslationVersion> TranslationVersions { get; } = [];

    /// <summary>
    /// Gets the claiming tasks owned by this tenant.
    /// </summary>
    public ICollection<ClaimTask> ClaimTasks { get; } = [];
}

/// <summary>
/// Represents a platform user that may join one or more tenants.
/// </summary>
public sealed class User
{
    /// <summary>
    /// Gets or sets the user primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the optional QQ identifier used for login or linking.
    /// </summary>
    public string? QqId { get; set; }

    /// <summary>
    /// Gets or sets the user-facing display name.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the optional user avatar URL.
    /// </summary>
    public string? AvatarUrl { get; set; }

    /// <summary>
    /// Gets or sets the password hash for username/password authentication.
    /// </summary>
    public string? PasswordHash { get; set; }

    /// <summary>
    /// Gets or sets when the user row was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the user row was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets the tenant memberships for this user.
    /// </summary>
    public ICollection<UserTenant> UserTenants { get; } = [];

    /// <summary>
    /// Gets the OAuth identities linked to this user.
    /// </summary>
    public ICollection<UserOAuth> UserOAuths { get; } = [];

    /// <summary>
    /// Gets the translation versions created by this user.
    /// </summary>
    public ICollection<TranslationVersion> CreatedTranslationVersions { get; } = [];

    /// <summary>
    /// Gets the claiming tasks created by this user.
    /// </summary>
    public ICollection<ClaimTask> CreatedClaimTasks { get; } = [];

    /// <summary>
    /// Gets the claiming assignments won by this user.
    /// </summary>
    public ICollection<ClaimAssignment> ClaimAssignments { get; } = [];
}

/// <summary>
/// Represents a user's role and lifecycle state within a tenant.
/// </summary>
public sealed class UserTenant
{
    /// <summary>
    /// Gets or sets the tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the user identifier.
    /// </summary>
    public long UserId { get; set; }

    /// <summary>
    /// Gets or sets the tenant role, such as normal, admin, or super admin.
    /// </summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the membership status.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the membership was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the membership was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the membership was soft-deleted.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Gets or sets the tenant navigation.
    /// </summary>
    public Tenant? Tenant { get; set; }

    /// <summary>
    /// Gets or sets the user navigation.
    /// </summary>
    public User? User { get; set; }
}

/// <summary>
/// Represents an external OAuth identity linked to a platform user.
/// </summary>
public sealed class UserOAuth
{
    /// <summary>
    /// Gets or sets the owning user identifier.
    /// </summary>
    public long UserId { get; set; }

    /// <summary>
    /// Gets or sets the OAuth provider type.
    /// </summary>
    public string OAuthType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the provider-specific OAuth subject identifier.
    /// </summary>
    public string OAuthId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the owning user navigation.
    /// </summary>
    public User? User { get; set; }
}

/// <summary>
/// Represents a navigable collection of stories from a source category.
/// </summary>
public sealed class StoryGroup
{
    /// <summary>
    /// Gets or sets the story group primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the normalized platform story type.
    /// </summary>
    public string StoryType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the upstream source type when available.
    /// </summary>
    public string? ExternalType { get; set; }

    /// <summary>
    /// Gets or sets the upstream group identifier when available.
    /// </summary>
    public string? ExternalId { get; set; }

    /// <summary>
    /// Gets or sets the optional display number from the upstream source.
    /// </summary>
    public int? DisplayNo { get; set; }

    /// <summary>
    /// Gets or sets the story group title.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional story group subtitle.
    /// </summary>
    public string? Subtitle { get; set; }

    /// <summary>
    /// Gets or sets source-specific metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the story group was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the story group was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the story group was soft-deleted.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Gets the stories contained in this group.
    /// </summary>
    public ICollection<Story> Stories { get; } = [];
}

/// <summary>
/// Represents a single source story that can be searched and translated.
/// </summary>
public sealed class Story
{
    /// <summary>
    /// Gets or sets the story primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the optional parent story group identifier.
    /// </summary>
    public long? GroupId { get; set; }

    /// <summary>
    /// Gets or sets the normalized platform story type.
    /// </summary>
    public string StoryType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the upstream scenario identifier.
    /// </summary>
    public string ScenarioId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the story title.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the order within its story group.
    /// </summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// Gets or sets source-specific metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the story was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the story was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the story was soft-deleted.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Gets or sets the parent story group navigation.
    /// </summary>
    public StoryGroup? Group { get; set; }

    /// <summary>
    /// Gets the shared source lines for this story.
    /// </summary>
    public ICollection<StorySourceLine> SourceLines { get; } = [];

    /// <summary>
    /// Gets the tenant-owned translation versions for this story.
    /// </summary>
    public ICollection<TranslationVersion> TranslationVersions { get; } = [];
}

/// <summary>
/// Represents a shared original text line in a story.
/// </summary>
public sealed class StorySourceLine
{
    /// <summary>
    /// Gets or sets the source line primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning story identifier.
    /// </summary>
    public long StoryId { get; set; }

    /// <summary>
    /// Gets or sets the line number within the story.
    /// </summary>
    public int LineNo { get; set; }

    /// <summary>
    /// Gets or sets the source line type.
    /// </summary>
    public string LineType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional speaker name.
    /// </summary>
    public string? Speaker { get; set; }

    /// <summary>
    /// Gets or sets the original line text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets source-specific metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the source line was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the source line was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning story navigation.
    /// </summary>
    public Story? Story { get; set; }

    /// <summary>
    /// Gets the tenant translation lines mapped to this source line.
    /// </summary>
    public ICollection<TranslationLine> TranslationLines { get; } = [];
}

/// <summary>
/// Represents a tenant-owned translation version for a story.
/// </summary>
public sealed class TranslationVersion
{
    /// <summary>
    /// Gets or sets the translation version primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the translated story identifier.
    /// </summary>
    public long StoryId { get; set; }

    /// <summary>
    /// Gets or sets the tenant-local version number for the story.
    /// </summary>
    public int VersionNo { get; set; }

    /// <summary>
    /// Gets or sets the optional translation version title.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets version-level metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets whether this translation version is published to unauthenticated open API reads.
    /// </summary>
    public bool IsPublished { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the user who created this version.
    /// </summary>
    public long CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets when the translation version was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the translation version was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the translation version was soft-deleted.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant navigation.
    /// </summary>
    public Tenant? Tenant { get; set; }

    /// <summary>
    /// Gets or sets the translated story navigation.
    /// </summary>
    public Story? Story { get; set; }

    /// <summary>
    /// Gets or sets the creator user navigation.
    /// </summary>
    public User? Creator { get; set; }

    /// <summary>
    /// Gets or sets the creator's tenant membership navigation.
    /// </summary>
    public UserTenant? CreatorMembership { get; set; }

    /// <summary>
    /// Gets the translated lines in this version.
    /// </summary>
    public ICollection<TranslationLine> Lines { get; } = [];
}

/// <summary>
/// Represents one translated line within a tenant translation version.
/// </summary>
public sealed class TranslationLine
{
    /// <summary>
    /// Gets or sets the translation line primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning translation version identifier.
    /// </summary>
    public long VersionId { get; set; }

    /// <summary>
    /// Gets or sets the source line identifier this translation maps to.
    /// </summary>
    public long SourceLineId { get; set; }

    /// <summary>
    /// Gets or sets the story identifier shared with the version and source line.
    /// </summary>
    public long StoryId { get; set; }

    /// <summary>
    /// Gets or sets the line number within the story.
    /// </summary>
    public int LineNo { get; set; }

    /// <summary>
    /// Gets or sets the optional translated speaker name.
    /// </summary>
    public string? Speaker { get; set; }

    /// <summary>
    /// Gets or sets the translated line text.
    /// </summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets translation-specific metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the translation line was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the translation line was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning translation version navigation.
    /// </summary>
    public TranslationVersion? Version { get; set; }

    /// <summary>
    /// Gets or sets the mapped source line navigation.
    /// </summary>
    public StorySourceLine? SourceLine { get; set; }
}

/// <summary>
/// Represents an external source synchronization job and its outcome.
/// </summary>
public sealed class SyncJob
{
    /// <summary>
    /// Gets or sets the sync job primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the sync job category.
    /// </summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets how the sync job was triggered.
    /// </summary>
    public string TriggerType { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the current sync job status.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the sync job started.
    /// </summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>
    /// Gets or sets when the sync job ended.
    /// </summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>
    /// Gets or sets the failure message when the job did not succeed.
    /// </summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// Gets or sets sync-specific metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the sync job row was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the sync job row was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Represents one tenant-scoped task that can expose role slots for claiming.
/// </summary>
public sealed class ClaimTask
{
    /// <summary>
    /// Gets or sets the claiming task primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the user-facing task title.
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional task description shown in the claiming lobby.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the optional display-only word count.
    /// </summary>
    public int? WordCount { get; set; }

    /// <summary>
    /// Gets or sets the optional display deadline.
    /// </summary>
    public DateTimeOffset? DeadlineAt { get; set; }

    /// <summary>
    /// Gets or sets when the task becomes claimable according to server time.
    /// </summary>
    public DateTimeOffset UnlockAt { get; set; }

    /// <summary>
    /// Gets or sets the task lifecycle status.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets whether this task was generated for the Demo experience.
    /// </summary>
    public bool IsDemo { get; set; }

    /// <summary>
    /// Gets or sets the creator user identifier; system-generated Demo tasks may leave it empty.
    /// </summary>
    public long? CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets task-specific metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the task row was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the task row was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the task row was soft-deleted.
    /// </summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant navigation.
    /// </summary>
    public Tenant? Tenant { get; set; }

    /// <summary>
    /// Gets or sets the creator user navigation when the task was created by a user.
    /// </summary>
    public User? Creator { get; set; }

    /// <summary>
    /// Gets or sets the creator's tenant membership navigation.
    /// </summary>
    public UserTenant? CreatorMembership { get; set; }

    /// <summary>
    /// Gets the role slots configured under this task.
    /// </summary>
    public ICollection<ClaimTaskRole> Roles { get; } = [];

    /// <summary>
    /// Gets the final role assignments created under this task.
    /// </summary>
    public ICollection<ClaimAssignment> Assignments { get; } = [];

    /// <summary>
    /// Gets the claim attempts submitted for this task.
    /// </summary>
    public ICollection<ClaimAttempt> Attempts { get; } = [];
}

/// <summary>
/// Represents one role slot under a claiming task.
/// </summary>
public sealed class ClaimTaskRole
{
    /// <summary>
    /// Gets or sets the role slot primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the claiming task identifier.
    /// </summary>
    public long TaskId { get; set; }

    /// <summary>
    /// Gets or sets the stable role key used by API contracts.
    /// </summary>
    public string RoleKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the role label shown to users.
    /// </summary>
    public string RoleLabel { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display order within the task.
    /// </summary>
    public int SortOrder { get; set; }

    /// <summary>
    /// Gets or sets when the role slot was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the role slot was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning task navigation.
    /// </summary>
    public ClaimTask? Task { get; set; }

    /// <summary>
    /// Gets the assignments created for this role slot.
    /// </summary>
    public ICollection<ClaimAssignment> Assignments { get; } = [];

    /// <summary>
    /// Gets the claim attempt choices that targeted this role slot.
    /// </summary>
    public ICollection<ClaimAttemptChoice> AttemptChoices { get; } = [];
}

/// <summary>
/// Represents the final user assignment for one claimed role slot.
/// </summary>
public sealed class ClaimAssignment
{
    /// <summary>
    /// Gets or sets the assignment primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the claiming task identifier.
    /// </summary>
    public long TaskId { get; set; }

    /// <summary>
    /// Gets or sets the role slot identifier that was won.
    /// </summary>
    public long TaskRoleId { get; set; }

    /// <summary>
    /// Gets or sets the user identifier that won the role slot.
    /// </summary>
    public long UserId { get; set; }

    /// <summary>
    /// Gets or sets the attempt identifier that produced this assignment.
    /// </summary>
    public long AttemptId { get; set; }

    /// <summary>
    /// Gets or sets when the role slot was assigned.
    /// </summary>
    public DateTimeOffset AssignedAt { get; set; }

    /// <summary>
    /// Gets or sets the assignment lifecycle status.
    /// </summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the assignment row was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets when the assignment row was last updated.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning task navigation.
    /// </summary>
    public ClaimTask? Task { get; set; }

    /// <summary>
    /// Gets or sets the claimed role slot navigation.
    /// </summary>
    public ClaimTaskRole? TaskRole { get; set; }

    /// <summary>
    /// Gets or sets the attempt navigation that produced this assignment.
    /// </summary>
    public ClaimAttempt? Attempt { get; set; }

    /// <summary>
    /// Gets or sets the assigned user navigation.
    /// </summary>
    public User? User { get; set; }

    /// <summary>
    /// Gets or sets the assigned user's tenant membership navigation.
    /// </summary>
    public UserTenant? UserMembership { get; set; }
}

/// <summary>
/// Represents one submitted claim request and its final decision.
/// </summary>
public sealed class ClaimAttempt
{
    /// <summary>
    /// Gets or sets the claim attempt primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the claiming task identifier.
    /// </summary>
    public long TaskId { get; set; }

    /// <summary>
    /// Gets or sets the submitting user identifier.
    /// </summary>
    public long UserId { get; set; }

    /// <summary>
    /// Gets or sets when API Service received the external request.
    /// </summary>
    public DateTimeOffset ReceivedAt { get; set; }

    /// <summary>
    /// Gets or sets the server-assigned arrival sequence used for claim ordering.
    /// </summary>
    public long ArrivalSequence { get; set; }

    /// <summary>
    /// Gets or sets when the backend finished deciding this attempt.
    /// </summary>
    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>
    /// Gets or sets the final attempt result.
    /// </summary>
    public string Result { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the role slot that was assigned, when the attempt succeeded.
    /// </summary>
    public long? AssignedTaskRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Aliyun captcha service request identifier.
    /// </summary>
    public string? CaptchaRequestId { get; set; }

    /// <summary>
    /// Gets or sets the Aliyun captcha response code.
    /// </summary>
    public string? CaptchaCode { get; set; }

    /// <summary>
    /// Gets or sets the Aliyun captcha verification code.
    /// </summary>
    public string? CaptchaVerifyCode { get; set; }

    /// <summary>
    /// Gets or sets the Aliyun captcha certify identifier.
    /// </summary>
    public string? CaptchaCertifyId { get; set; }

    /// <summary>
    /// Gets or sets the client IP retained only for administrator audit views.
    /// </summary>
    public IPAddress? ClientIp { get; set; }

    /// <summary>
    /// Gets or sets the trace identifier associated with the claim request.
    /// </summary>
    public string? TraceId { get; set; }

    /// <summary>
    /// Gets or sets the optional client-reported time offset used for diagnostics.
    /// </summary>
    public long? ClientTimeOffsetMs { get; set; }

    /// <summary>
    /// Gets or sets client environment metadata stored as JSON.
    /// </summary>
    public string? Metadata { get; set; }

    /// <summary>
    /// Gets or sets when the attempt row was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning task navigation.
    /// </summary>
    public ClaimTask? Task { get; set; }

    /// <summary>
    /// Gets or sets the submitting user navigation.
    /// </summary>
    public User? User { get; set; }

    /// <summary>
    /// Gets or sets the submitting user's tenant membership navigation.
    /// </summary>
    public UserTenant? UserMembership { get; set; }

    /// <summary>
    /// Gets or sets the assigned role slot navigation when the attempt succeeded.
    /// </summary>
    public ClaimTaskRole? AssignedTaskRole { get; set; }

    /// <summary>
    /// Gets the role preferences submitted with this attempt.
    /// </summary>
    public ICollection<ClaimAttemptChoice> Choices { get; } = [];

    /// <summary>
    /// Gets assignments produced by this attempt.
    /// </summary>
    public ICollection<ClaimAssignment> Assignments { get; } = [];
}

/// <summary>
/// Represents one role preference item within a claim attempt.
/// </summary>
public sealed class ClaimAttemptChoice
{
    /// <summary>
    /// Gets or sets the attempt choice primary key.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the owning tenant identifier.
    /// </summary>
    public long TenantId { get; set; }

    /// <summary>
    /// Gets or sets the claim attempt identifier.
    /// </summary>
    public long AttemptId { get; set; }

    /// <summary>
    /// Gets or sets the claiming task identifier.
    /// </summary>
    public long TaskId { get; set; }

    /// <summary>
    /// Gets or sets the role slot identifier targeted by this preference.
    /// </summary>
    public long TaskRoleId { get; set; }

    /// <summary>
    /// Gets or sets the 1-based user preference order.
    /// </summary>
    public int PreferenceOrder { get; set; }

    /// <summary>
    /// Gets or sets the per-choice decision result.
    /// </summary>
    public string Result { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets when the attempt choice row was created.
    /// </summary>
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>
    /// Gets or sets the owning attempt navigation.
    /// </summary>
    public ClaimAttempt? Attempt { get; set; }

    /// <summary>
    /// Gets or sets the owning task navigation.
    /// </summary>
    public ClaimTask? Task { get; set; }

    /// <summary>
    /// Gets or sets the preferred role slot navigation.
    /// </summary>
    public ClaimTaskRole? TaskRole { get; set; }
}

/// <summary>
/// Defines stable lifecycle states for claiming tasks.
/// </summary>
public static class ClaimTaskStatuses
{
    /// <summary>
    /// The task is editable and invisible to normal members.
    /// </summary>
    public const string Draft = "draft";

    /// <summary>
    /// The task is visible to normal members and can be claimed after unlock time.
    /// </summary>
    public const string Published = "published";

    /// <summary>
    /// The task has been cancelled and can no longer be claimed.
    /// </summary>
    public const string Cancelled = "cancelled";
}

/// <summary>
/// Defines stable role keys for claiming task role slots.
/// </summary>
public static class ClaimRoleKeys
{
    /// <summary>
    /// Translation and approval role slot.
    /// </summary>
    public const string TranslationApproval = "translation_approval";

    /// <summary>
    /// Proofreading role slot.
    /// </summary>
    public const string Proofreading = "proofreading";

    /// <summary>
    /// Timing role slot.
    /// </summary>
    public const string Timing = "timing";

    /// <summary>
    /// Timing review role slot.
    /// </summary>
    public const string TimingReview = "timing_review";

    /// <summary>
    /// Typesetting role slot.
    /// </summary>
    public const string Typesetting = "typesetting";
}

/// <summary>
/// Defines stable lifecycle states for claiming assignments.
/// </summary>
public static class ClaimAssignmentStatuses
{
    /// <summary>
    /// The assignment is the effective winner for the role slot.
    /// </summary>
    public const string Active = "active";

    /// <summary>
    /// The assignment has been revoked by a later operational process.
    /// </summary>
    public const string Revoked = "revoked";
}

/// <summary>
/// Defines stable result values for claim attempts.
/// </summary>
public static class ClaimAttemptResults
{
    /// <summary>
    /// The attempt has been recorded but not yet decided.
    /// </summary>
    public const string Pending = "pending";

    /// <summary>
    /// The attempt successfully claimed one role slot.
    /// </summary>
    public const string Succeeded = "succeeded";

    /// <summary>
    /// All requested role slots were already unavailable.
    /// </summary>
    public const string NoAvailableRole = "no_available_role";

    /// <summary>
    /// The task was not unlocked when the attempt was decided.
    /// </summary>
    public const string NotUnlocked = "not_unlocked";

    /// <summary>
    /// Aliyun captcha verification failed for the attempt.
    /// </summary>
    public const string CaptchaFailed = "captcha_failed";

    /// <summary>
    /// The task was cancelled when the attempt was decided.
    /// </summary>
    public const string Cancelled = "cancelled";

    /// <summary>
    /// The user was not allowed to claim the task.
    /// </summary>
    public const string Forbidden = "forbidden";

    /// <summary>
    /// The submitted request was invalid.
    /// </summary>
    public const string InvalidRequest = "invalid_request";
}

/// <summary>
/// Defines stable result values for claim attempt role choices.
/// </summary>
public static class ClaimAttemptChoiceResults
{
    /// <summary>
    /// The choice has been recorded but not yet decided.
    /// </summary>
    public const string Pending = "pending";

    /// <summary>
    /// The choice produced an assignment.
    /// </summary>
    public const string Assigned = "assigned";

    /// <summary>
    /// The role slot was already claimed before this choice could win.
    /// </summary>
    public const string AlreadyClaimed = "already_claimed";

    /// <summary>
    /// The choice was skipped because an earlier preference already assigned a role.
    /// </summary>
    public const string SkippedAfterAssignment = "skipped_after_assignment";

    /// <summary>
    /// The attempt failed before individual preferences could be evaluated.
    /// </summary>
    public const string NotEvaluated = "not_evaluated";

    /// <summary>
    /// The choice did not reference a valid role slot for the attempt.
    /// </summary>
    public const string InvalidChoice = "invalid_choice";
}
