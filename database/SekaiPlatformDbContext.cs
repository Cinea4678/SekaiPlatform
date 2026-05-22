using Microsoft.EntityFrameworkCore;

namespace SekaiPlatform.Database;

/// <summary>
/// EF Core context for tenants, users, story assets, translations, and sync jobs.
/// </summary>
/// <param name="options">The context options used to configure database access.</param>
public sealed class SekaiPlatformDbContext(DbContextOptions<SekaiPlatformDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Gets the tenant set.
    /// </summary>
    public DbSet<Tenant> Tenants => Set<Tenant>();

    /// <summary>
    /// Gets the user set.
    /// </summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>
    /// Gets the tenant membership set.
    /// </summary>
    public DbSet<UserTenant> UserTenants => Set<UserTenant>();

    /// <summary>
    /// Gets the linked OAuth identity set.
    /// </summary>
    public DbSet<UserOAuth> UserOAuths => Set<UserOAuth>();

    /// <summary>
    /// Gets the story group set.
    /// </summary>
    public DbSet<StoryGroup> StoryGroups => Set<StoryGroup>();

    /// <summary>
    /// Gets the story set.
    /// </summary>
    public DbSet<Story> Stories => Set<Story>();

    /// <summary>
    /// Gets the shared source line set.
    /// </summary>
    public DbSet<StorySourceLine> StorySourceLines => Set<StorySourceLine>();

    /// <summary>
    /// Gets the tenant translation version set.
    /// </summary>
    public DbSet<TranslationVersion> TranslationVersions => Set<TranslationVersion>();

    /// <summary>
    /// Gets the tenant translation line set.
    /// </summary>
    public DbSet<TranslationLine> TranslationLines => Set<TranslationLine>();

    /// <summary>
    /// Gets the sync job set.
    /// </summary>
    public DbSet<SyncJob> SyncJobs => Set<SyncJob>();

    /// <summary>
    /// Gets the claiming task set.
    /// </summary>
    public DbSet<ClaimTask> ClaimTasks => Set<ClaimTask>();

    /// <summary>
    /// Gets the claiming task role slot set.
    /// </summary>
    public DbSet<ClaimTaskRole> ClaimTaskRoles => Set<ClaimTaskRole>();

    /// <summary>
    /// Gets the claiming assignment set.
    /// </summary>
    public DbSet<ClaimAssignment> ClaimAssignments => Set<ClaimAssignment>();

    /// <summary>
    /// Gets the claiming attempt set.
    /// </summary>
    public DbSet<ClaimAttempt> ClaimAttempts => Set<ClaimAttempt>();

    /// <summary>
    /// Gets the claiming attempt choice set.
    /// </summary>
    public DbSet<ClaimAttemptChoice> ClaimAttemptChoices => Set<ClaimAttemptChoice>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ConfigureTenants(modelBuilder);
        ConfigureUsers(modelBuilder);
        ConfigureUserTenants(modelBuilder);
        ConfigureUserOAuthes(modelBuilder);
        ConfigureStoryGroups(modelBuilder);
        ConfigureStories(modelBuilder);
        ConfigureStorySourceLines(modelBuilder);
        ConfigureTranslationVersions(modelBuilder);
        ConfigureTranslationLines(modelBuilder);
        ConfigureSyncJobs(modelBuilder);
        ConfigureClaimTasks(modelBuilder);
        ConfigureClaimTaskRoles(modelBuilder);
        ConfigureClaimAttempts(modelBuilder);
        ConfigureClaimAssignments(modelBuilder);
        ConfigureClaimAttemptChoices(modelBuilder);
    }

    /// <summary>
    /// Configures tenant table mapping and unique names.
    /// </summary>
    private static void ConfigureTenants(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("tenants");
            entity.HasKey(tenant => tenant.Id);
            entity.Property(tenant => tenant.Id).HasColumnName("id");
            entity.Property(tenant => tenant.Name).HasColumnName("name").HasMaxLength(64).IsRequired();
            entity.Property(tenant => tenant.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(512);
            entity.HasIndex(tenant => tenant.Name).IsUnique();
        });
    }

    /// <summary>
    /// Configures user table mapping and login identifier uniqueness.
    /// </summary>
    private static void ConfigureUsers(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(user => user.Id);
            entity.Property(user => user.Id).HasColumnName("id");
            entity.Property(user => user.QqId).HasColumnName("qq_id").HasMaxLength(32);
            entity.Property(user => user.DisplayName).HasColumnName("display_name").HasMaxLength(128);
            entity.Property(user => user.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(512);
            entity.Property(user => user.PasswordHash).HasColumnName("password_hash").HasMaxLength(255);
            entity.Property(user => user.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(user => user.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(user => user.QqId).IsUnique();
        });
    }

    /// <summary>
    /// Configures tenant memberships, role and status constraints, and tenant/user relationships.
    /// </summary>
    private static void ConfigureUserTenants(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserTenant>(entity =>
        {
            entity.ToTable("user_tenants", table =>
            {
                table.HasCheckConstraint(
                    "CK_user_tenants_role",
                    "role IN ('normal', 'admin', 'super_admin')");
                table.HasCheckConstraint(
                    "CK_user_tenants_status",
                    "status IN ('active', 'disabled', 'deleted')");
            });
            entity.HasKey(userTenant => new { userTenant.TenantId, userTenant.UserId });
            entity.Property(userTenant => userTenant.TenantId).HasColumnName("tenant_id");
            entity.Property(userTenant => userTenant.UserId).HasColumnName("user_id");
            entity.Property(userTenant => userTenant.Role).HasColumnName("role").HasMaxLength(32).IsRequired();
            entity.Property(userTenant => userTenant.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(userTenant => userTenant.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(userTenant => userTenant.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(userTenant => userTenant.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
            entity.HasOne(userTenant => userTenant.Tenant)
                .WithMany(tenant => tenant.UserTenants)
                .HasForeignKey(userTenant => userTenant.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(userTenant => userTenant.User)
                .WithMany(user => user.UserTenants)
                .HasForeignKey(userTenant => userTenant.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures linked OAuth identities and their owning user relationship.
    /// </summary>
    private static void ConfigureUserOAuthes(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserOAuth>(entity =>
        {
            entity.ToTable("user_oauthes");
            entity.HasKey(userOAuth => new { userOAuth.OAuthType, userOAuth.OAuthId });
            entity.Property(userOAuth => userOAuth.UserId).HasColumnName("user_id");
            entity.Property(userOAuth => userOAuth.OAuthType).HasColumnName("oauth_type").HasMaxLength(32).IsRequired();
            entity.Property(userOAuth => userOAuth.OAuthId).HasColumnName("oauth_id").HasMaxLength(512).IsRequired();
            entity.HasIndex(userOAuth => userOAuth.UserId);
            entity.HasOne(userOAuth => userOAuth.User)
                .WithMany(user => user.UserOAuths)
                .HasForeignKey(userOAuth => userOAuth.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures story group mapping, story type constraints, and upstream identity uniqueness.
    /// </summary>
    private static void ConfigureStoryGroups(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoryGroup>(entity =>
        {
            entity.ToTable("story_groups", table =>
            {
                table.HasCheckConstraint(
                    "CK_story_groups_story_type",
                    "story_type IN ('event_story', 'card_story', 'main_story', 'area_talk', 'special_story')");
            });
            entity.HasKey(storyGroup => storyGroup.Id);
            entity.Property(storyGroup => storyGroup.Id).HasColumnName("id");
            entity.Property(storyGroup => storyGroup.StoryType).HasColumnName("story_type").HasMaxLength(32).IsRequired();
            entity.Property(storyGroup => storyGroup.ExternalType).HasColumnName("external_type").HasMaxLength(32);
            entity.Property(storyGroup => storyGroup.ExternalId).HasColumnName("external_id").HasMaxLength(128);
            entity.Property(storyGroup => storyGroup.DisplayNo).HasColumnName("display_no");
            entity.Property(storyGroup => storyGroup.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
            entity.Property(storyGroup => storyGroup.Subtitle).HasColumnName("subtitle").HasMaxLength(255);
            entity.Property(storyGroup => storyGroup.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(storyGroup => storyGroup.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(storyGroup => storyGroup.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(storyGroup => storyGroup.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(storyGroup => new { storyGroup.StoryType, storyGroup.ExternalType, storyGroup.ExternalId })
                .IsUnique()
                .AreNullsDistinct(false);
        });
    }

    /// <summary>
    /// Configures story mapping, story type constraints, and optional group ownership.
    /// </summary>
    private static void ConfigureStories(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Story>(entity =>
        {
            entity.ToTable("stories", table =>
            {
                table.HasCheckConstraint(
                    "CK_stories_story_type",
                    "story_type IN ('event_story', 'card_story', 'main_story', 'area_talk', 'special_story')");
            });
            entity.HasKey(story => story.Id);
            entity.Property(story => story.Id).HasColumnName("id");
            entity.Property(story => story.GroupId).HasColumnName("group_id");
            entity.Property(story => story.StoryType).HasColumnName("story_type").HasMaxLength(32).IsRequired();
            entity.Property(story => story.ScenarioId).HasColumnName("scenario_id").HasMaxLength(255).IsRequired();
            entity.Property(story => story.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
            entity.Property(story => story.SortOrder).HasColumnName("sort_order").IsRequired();
            entity.Property(story => story.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(story => story.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(story => story.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(story => story.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(story => new { story.StoryType, story.ScenarioId }).IsUnique();
            entity.HasOne(story => story.Group)
                .WithMany(storyGroup => storyGroup.Stories)
                .HasForeignKey(story => story.GroupId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures shared source lines and their story-scoped line ordering.
    /// </summary>
    private static void ConfigureStorySourceLines(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StorySourceLine>(entity =>
        {
            entity.ToTable("story_source_lines", table =>
            {
                table.HasCheckConstraint(
                    "CK_story_source_lines_line_type",
                    "line_type IN ('dialogue', 'scene', 'upper_scene', 'choice', 'separator')");
            });
            entity.HasKey(sourceLine => sourceLine.Id);
            entity.HasAlternateKey(sourceLine => new { sourceLine.Id, sourceLine.StoryId });
            entity.Property(sourceLine => sourceLine.Id).HasColumnName("id");
            entity.Property(sourceLine => sourceLine.StoryId).HasColumnName("story_id");
            entity.Property(sourceLine => sourceLine.LineNo).HasColumnName("line_no").IsRequired();
            entity.Property(sourceLine => sourceLine.LineType).HasColumnName("line_type").HasMaxLength(32).IsRequired();
            entity.Property(sourceLine => sourceLine.Speaker).HasColumnName("speaker").HasMaxLength(128);
            entity.Property(sourceLine => sourceLine.Text).HasColumnName("text").IsRequired();
            entity.Property(sourceLine => sourceLine.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(sourceLine => sourceLine.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(sourceLine => sourceLine.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(sourceLine => new { sourceLine.StoryId, sourceLine.LineNo }).IsUnique();
            entity.HasOne(sourceLine => sourceLine.Story)
                .WithMany(story => story.SourceLines)
                .HasForeignKey(sourceLine => sourceLine.StoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures tenant translation versions and creator membership integrity.
    /// </summary>
    private static void ConfigureTranslationVersions(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TranslationVersion>(entity =>
        {
            entity.ToTable("translation_versions");
            entity.HasKey(version => version.Id);
            entity.HasAlternateKey(version => new { version.Id, version.StoryId });
            entity.Property(version => version.Id).HasColumnName("id");
            entity.Property(version => version.TenantId).HasColumnName("tenant_id");
            entity.Property(version => version.StoryId).HasColumnName("story_id");
            entity.Property(version => version.VersionNo).HasColumnName("version_no").IsRequired();
            entity.Property(version => version.Title).HasColumnName("title").HasMaxLength(255);
            entity.Property(version => version.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(version => version.IsPublished).HasColumnName("is_published").HasColumnType("boolean").HasDefaultValue(false).IsRequired();
            entity.Property(version => version.CreatedBy).HasColumnName("created_by");
            entity.Property(version => version.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(version => version.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(version => version.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(version => new { version.TenantId, version.StoryId, version.VersionNo }).IsUnique();
            entity.HasOne(version => version.Tenant)
                .WithMany(tenant => tenant.TranslationVersions)
                .HasForeignKey(version => version.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(version => version.Story)
                .WithMany(story => story.TranslationVersions)
                .HasForeignKey(version => version.StoryId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(version => version.Creator)
                .WithMany(user => user.CreatedTranslationVersions)
                .HasForeignKey(version => version.CreatedBy)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(version => version.CreatorMembership)
                .WithMany()
                .HasForeignKey(version => new { version.TenantId, version.CreatedBy })
                .HasPrincipalKey(userTenant => new { userTenant.TenantId, userTenant.UserId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures translated lines and enforces mapping to the same story as their version and source line.
    /// </summary>
    private static void ConfigureTranslationLines(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TranslationLine>(entity =>
        {
            entity.ToTable("translation_lines");
            entity.HasKey(line => line.Id);
            entity.Property(line => line.Id).HasColumnName("id");
            entity.Property(line => line.VersionId).HasColumnName("version_id");
            entity.Property(line => line.SourceLineId).HasColumnName("source_line_id");
            entity.Property(line => line.StoryId).HasColumnName("story_id");
            entity.Property(line => line.LineNo).HasColumnName("line_no").IsRequired();
            entity.Property(line => line.Speaker).HasColumnName("speaker").HasMaxLength(128);
            entity.Property(line => line.Text).HasColumnName("text").IsRequired();
            entity.Property(line => line.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(line => line.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(line => line.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(line => new { line.VersionId, line.LineNo }).IsUnique();
            entity.HasIndex(line => new { line.VersionId, line.SourceLineId }).IsUnique();
            entity.HasOne(line => line.Version)
                .WithMany(version => version.Lines)
                .HasForeignKey(line => new { line.VersionId, line.StoryId })
                .HasPrincipalKey(version => new { version.Id, version.StoryId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(line => line.SourceLine)
                .WithMany(sourceLine => sourceLine.TranslationLines)
                .HasForeignKey(line => new { line.SourceLineId, line.StoryId })
                .HasPrincipalKey(sourceLine => new { sourceLine.Id, sourceLine.StoryId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures sync job mapping and allowed trigger/status values.
    /// </summary>
    private static void ConfigureSyncJobs(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SyncJob>(entity =>
        {
            entity.ToTable("sync_jobs", table =>
            {
                table.HasCheckConstraint(
                    "CK_sync_jobs_trigger_type",
                    "trigger_type IN ('manual', 'scheduled')");
                table.HasCheckConstraint(
                    "CK_sync_jobs_status",
                    "status IN ('pending', 'running', 'succeeded', 'failed')");
            });
            entity.HasKey(syncJob => syncJob.Id);
            entity.Property(syncJob => syncJob.Id).HasColumnName("id");
            entity.Property(syncJob => syncJob.JobType).HasColumnName("job_type").HasMaxLength(64).IsRequired();
            entity.Property(syncJob => syncJob.TriggerType).HasColumnName("trigger_type").HasMaxLength(32).IsRequired();
            entity.Property(syncJob => syncJob.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(syncJob => syncJob.StartedAt).HasColumnName("started_at").HasColumnType("timestamp with time zone");
            entity.Property(syncJob => syncJob.EndedAt).HasColumnName("ended_at").HasColumnType("timestamp with time zone");
            entity.Property(syncJob => syncJob.ErrorMessage).HasColumnName("error_message");
            entity.Property(syncJob => syncJob.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(syncJob => syncJob.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(syncJob => syncJob.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(syncJob => new { syncJob.Status, syncJob.CreatedAt });
        });
    }

    /// <summary>
    /// Configures claiming tasks and their tenant-scoped creator membership relationship.
    /// </summary>
    private static void ConfigureClaimTasks(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimTask>(entity =>
        {
            entity.ToTable("claim_tasks", table =>
            {
                table.HasCheckConstraint(
                    "CK_claim_tasks_status",
                    "status IN ('draft', 'published', 'cancelled')");
            });
            entity.HasKey(task => task.Id);
            entity.HasAlternateKey(task => new { task.Id, task.TenantId });
            entity.Property(task => task.Id).HasColumnName("id");
            entity.Property(task => task.TenantId).HasColumnName("tenant_id");
            entity.Property(task => task.Title).HasColumnName("title").HasMaxLength(255).IsRequired();
            entity.Property(task => task.Description).HasColumnName("description");
            entity.Property(task => task.WordCount).HasColumnName("word_count");
            entity.Property(task => task.DeadlineAt).HasColumnName("deadline_at").HasColumnType("timestamp with time zone");
            entity.Property(task => task.UnlockAt).HasColumnName("unlock_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(task => task.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(task => task.IsDemo).HasColumnName("is_demo").HasColumnType("boolean").HasDefaultValue(false).IsRequired();
            entity.Property(task => task.CreatedBy).HasColumnName("created_by");
            entity.Property(task => task.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(task => task.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(task => task.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(task => task.DeletedAt).HasColumnName("deleted_at").HasColumnType("timestamp with time zone");
            entity.HasIndex(task => new { task.TenantId, task.Status, task.UnlockAt });
            entity.HasOne(task => task.Tenant)
                .WithMany(tenant => tenant.ClaimTasks)
                .HasForeignKey(task => task.TenantId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(task => task.Creator)
                .WithMany(user => user.CreatedClaimTasks)
                .HasForeignKey(task => task.CreatedBy)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(task => task.CreatorMembership)
                .WithMany()
                .HasForeignKey(task => new { task.TenantId, task.CreatedBy })
                .HasPrincipalKey(userTenant => new { userTenant.TenantId, userTenant.UserId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures role slots under claiming tasks and their stable role key constraints.
    /// </summary>
    private static void ConfigureClaimTaskRoles(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimTaskRole>(entity =>
        {
            entity.ToTable("claim_task_roles", table =>
            {
                table.HasCheckConstraint(
                    "CK_claim_task_roles_role_key",
                    "role_key IN ('translation_approval', 'proofreading', 'timing', 'timing_review', 'typesetting')");
            });
            entity.HasKey(role => role.Id);
            entity.HasAlternateKey(role => new { role.Id, role.TaskId, role.TenantId });
            entity.Property(role => role.Id).HasColumnName("id");
            entity.Property(role => role.TenantId).HasColumnName("tenant_id");
            entity.Property(role => role.TaskId).HasColumnName("task_id");
            entity.Property(role => role.RoleKey).HasColumnName("role_key").HasMaxLength(64).IsRequired();
            entity.Property(role => role.RoleLabel).HasColumnName("role_label").HasMaxLength(64).IsRequired();
            entity.Property(role => role.SortOrder).HasColumnName("sort_order").IsRequired();
            entity.Property(role => role.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(role => role.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(role => new { role.TaskId, role.RoleKey }).IsUnique();
            entity.HasOne(role => role.Task)
                .WithMany(task => task.Roles)
                .HasForeignKey(role => new { role.TaskId, role.TenantId })
                .HasPrincipalKey(task => new { task.Id, task.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures claim attempts, audit fields, and delegated user membership integrity.
    /// </summary>
    private static void ConfigureClaimAttempts(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimAttempt>(entity =>
        {
            entity.ToTable("claim_attempts", table =>
            {
                table.HasCheckConstraint(
                    "CK_claim_attempts_result",
                    "result IN ('pending', 'succeeded', 'no_available_role', 'not_unlocked', 'captcha_failed', 'cancelled', 'forbidden', 'invalid_request')");
            });
            entity.HasKey(attempt => attempt.Id);
            entity.HasAlternateKey(attempt => new { attempt.Id, attempt.TaskId, attempt.TenantId });
            entity.HasAlternateKey(attempt => new { attempt.Id, attempt.TaskId, attempt.TenantId, attempt.UserId });
            entity.Property(attempt => attempt.Id).HasColumnName("id");
            entity.Property(attempt => attempt.TenantId).HasColumnName("tenant_id");
            entity.Property(attempt => attempt.TaskId).HasColumnName("task_id");
            entity.Property(attempt => attempt.UserId).HasColumnName("user_id");
            entity.Property(attempt => attempt.ReceivedAt).HasColumnName("received_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(attempt => attempt.ArrivalSequence).HasColumnName("arrival_sequence").IsRequired();
            entity.Property(attempt => attempt.DecidedAt).HasColumnName("decided_at").HasColumnType("timestamp with time zone");
            entity.Property(attempt => attempt.Result).HasColumnName("result").HasMaxLength(64).IsRequired();
            entity.Property(attempt => attempt.AssignedTaskRoleId).HasColumnName("assigned_task_role_id");
            entity.Property(attempt => attempt.CaptchaRequestId).HasColumnName("captcha_request_id").HasMaxLength(128);
            entity.Property(attempt => attempt.CaptchaCode).HasColumnName("captcha_code").HasMaxLength(64);
            entity.Property(attempt => attempt.CaptchaVerifyCode).HasColumnName("captcha_verify_code").HasMaxLength(32);
            entity.Property(attempt => attempt.CaptchaCertifyId).HasColumnName("captcha_certify_id").HasMaxLength(128);
            entity.Property(attempt => attempt.ClientIp).HasColumnName("client_ip").HasColumnType("inet");
            entity.Property(attempt => attempt.TraceId).HasColumnName("trace_id").HasMaxLength(128);
            entity.Property(attempt => attempt.ClientTimeOffsetMs).HasColumnName("client_time_offset_ms");
            entity.Property(attempt => attempt.Metadata).HasColumnName("metadata").HasColumnType("jsonb");
            entity.Property(attempt => attempt.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(attempt => new { attempt.TenantId, attempt.TaskId, attempt.ArrivalSequence }).IsUnique();
            entity.HasIndex(attempt => new { attempt.TenantId, attempt.UserId, attempt.CreatedAt });
            entity.HasOne(attempt => attempt.Task)
                .WithMany(task => task.Attempts)
                .HasForeignKey(attempt => new { attempt.TaskId, attempt.TenantId })
                .HasPrincipalKey(task => new { task.Id, task.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(attempt => attempt.User)
                .WithMany()
                .HasForeignKey(attempt => attempt.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(attempt => attempt.UserMembership)
                .WithMany()
                .HasForeignKey(attempt => new { attempt.TenantId, attempt.UserId })
                .HasPrincipalKey(userTenant => new { userTenant.TenantId, userTenant.UserId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(attempt => attempt.AssignedTaskRole)
                .WithMany()
                .HasForeignKey(attempt => new { attempt.AssignedTaskRoleId, attempt.TaskId, attempt.TenantId })
                .HasPrincipalKey(role => new { role.Id, role.TaskId, role.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures final claiming assignments and the per-role active uniqueness guard.
    /// </summary>
    private static void ConfigureClaimAssignments(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimAssignment>(entity =>
        {
            entity.ToTable("claim_assignments", table =>
            {
                table.HasCheckConstraint(
                    "CK_claim_assignments_status",
                    "status IN ('active', 'revoked')");
            });
            entity.HasKey(assignment => assignment.Id);
            entity.Property(assignment => assignment.Id).HasColumnName("id");
            entity.Property(assignment => assignment.TenantId).HasColumnName("tenant_id");
            entity.Property(assignment => assignment.TaskId).HasColumnName("task_id");
            entity.Property(assignment => assignment.TaskRoleId).HasColumnName("task_role_id");
            entity.Property(assignment => assignment.UserId).HasColumnName("user_id");
            entity.Property(assignment => assignment.AttemptId).HasColumnName("attempt_id");
            entity.Property(assignment => assignment.AssignedAt).HasColumnName("assigned_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(assignment => assignment.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            entity.Property(assignment => assignment.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(assignment => assignment.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(assignment => assignment.TaskRoleId)
                .IsUnique()
                .HasFilter("status = 'active'");
            entity.HasIndex(assignment => new { assignment.TenantId, assignment.UserId, assignment.AssignedAt });
            entity.HasOne(assignment => assignment.Task)
                .WithMany(task => task.Assignments)
                .HasForeignKey(assignment => new { assignment.TaskId, assignment.TenantId })
                .HasPrincipalKey(task => new { task.Id, task.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(assignment => assignment.TaskRole)
                .WithMany(role => role.Assignments)
                .HasForeignKey(assignment => new { assignment.TaskRoleId, assignment.TaskId, assignment.TenantId })
                .HasPrincipalKey(role => new { role.Id, role.TaskId, role.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(assignment => assignment.Attempt)
                .WithMany(attempt => attempt.Assignments)
                .HasForeignKey(assignment => new
                {
                    assignment.AttemptId,
                    assignment.TaskId,
                    assignment.TenantId,
                    assignment.UserId
                })
                .HasPrincipalKey(attempt => new
                {
                    attempt.Id,
                    attempt.TaskId,
                    attempt.TenantId,
                    attempt.UserId
                })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(assignment => assignment.User)
                .WithMany(user => user.ClaimAssignments)
                .HasForeignKey(assignment => assignment.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(assignment => assignment.UserMembership)
                .WithMany()
                .HasForeignKey(assignment => new { assignment.TenantId, assignment.UserId })
                .HasPrincipalKey(userTenant => new { userTenant.TenantId, userTenant.UserId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    /// <summary>
    /// Configures claim attempt role choices and their attempt-scoped uniqueness constraints.
    /// </summary>
    private static void ConfigureClaimAttemptChoices(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimAttemptChoice>(entity =>
        {
            entity.ToTable("claim_attempt_choices", table =>
            {
                table.HasCheckConstraint(
                    "CK_claim_attempt_choices_result",
                    "result IN ('pending', 'assigned', 'already_claimed', 'skipped_after_assignment', 'not_evaluated', 'invalid_choice')");
            });
            entity.HasKey(choice => choice.Id);
            entity.Property(choice => choice.Id).HasColumnName("id");
            entity.Property(choice => choice.TenantId).HasColumnName("tenant_id");
            entity.Property(choice => choice.AttemptId).HasColumnName("attempt_id");
            entity.Property(choice => choice.TaskId).HasColumnName("task_id");
            entity.Property(choice => choice.TaskRoleId).HasColumnName("task_role_id");
            entity.Property(choice => choice.PreferenceOrder).HasColumnName("preference_order").IsRequired();
            entity.Property(choice => choice.Result).HasColumnName("result").HasMaxLength(64).IsRequired();
            entity.Property(choice => choice.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
            entity.HasIndex(choice => new { choice.AttemptId, choice.PreferenceOrder }).IsUnique();
            entity.HasIndex(choice => new { choice.AttemptId, choice.TaskRoleId }).IsUnique();
            entity.HasOne(choice => choice.Attempt)
                .WithMany(attempt => attempt.Choices)
                .HasForeignKey(choice => new { choice.AttemptId, choice.TaskId, choice.TenantId })
                .HasPrincipalKey(attempt => new { attempt.Id, attempt.TaskId, attempt.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(choice => choice.Task)
                .WithMany()
                .HasForeignKey(choice => new { choice.TaskId, choice.TenantId })
                .HasPrincipalKey(task => new { task.Id, task.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(choice => choice.TaskRole)
                .WithMany(role => role.AttemptChoices)
                .HasForeignKey(choice => new { choice.TaskRoleId, choice.TaskId, choice.TenantId })
                .HasPrincipalKey(role => new { role.Id, role.TaskId, role.TenantId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
