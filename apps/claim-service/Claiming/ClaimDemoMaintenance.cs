using Microsoft.EntityFrameworkCore;
using SekaiPlatform.Database;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Defines the rolling Demo task timing policy and shared cleanup operations.
/// </summary>
internal static class ClaimDemoMaintenance
{
    /// <summary>
    /// Gets the interval between generated Demo unlock windows.
    /// </summary>
    public static readonly TimeSpan RollInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Gets how long a Demo task remains visible after it unlocks.
    /// </summary>
    public static readonly TimeSpan RetentionAfterUnlock = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets how often the background cleanup worker scans expired Demo tasks.
    /// </summary>
    public static readonly TimeSpan CleanupInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Returns the next minute boundary used as the rolling Demo unlock time.
    /// </summary>
    /// <param name="now">The current server time.</param>
    /// <returns>A UTC unlock time that is later than <paramref name="now"/> and no more than one minute away.</returns>
    public static DateTimeOffset GetNextUnlockAt(DateTimeOffset now)
    {
        var utc = now.ToUniversalTime();
        return new DateTimeOffset(
            utc.Year,
            utc.Month,
            utc.Day,
            utc.Hour,
            utc.Minute,
            0,
            TimeSpan.Zero).Add(RollInterval);
    }

    /// <summary>
    /// Checks whether a Demo task should be hidden and rejected after its rolling window expires.
    /// </summary>
    /// <param name="unlockAt">The Demo task unlock time.</param>
    /// <param name="now">The current server time.</param>
    /// <returns>True when the task unlocked at least five minutes ago.</returns>
    public static bool IsExpired(DateTimeOffset unlockAt, DateTimeOffset now)
    {
        return unlockAt <= now.Subtract(RetentionAfterUnlock);
    }

    /// <summary>
    /// Soft-deletes expired Demo tasks so existing audit rows keep their foreign-key history.
    /// </summary>
    /// <param name="dbContext">The platform database context.</param>
    /// <param name="now">The cleanup timestamp.</param>
    /// <param name="tenantId">An optional tenant scope; null scans all tenants.</param>
    /// <param name="cancellationToken">Cancellation token for the database operation.</param>
    /// <returns>The number of Demo tasks marked deleted.</returns>
    public static Task<int> SoftDeleteExpiredDemoTasksAsync(
        SekaiPlatformDbContext dbContext,
        DateTimeOffset now,
        long? tenantId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.ClaimTasks
            .Where(task =>
                task.IsDemo
                && task.DeletedAt == null
                && task.UnlockAt <= now.Subtract(RetentionAfterUnlock));
        if (tenantId is not null)
        {
            query = query.Where(task => task.TenantId == tenantId.Value);
        }

        return query.ExecuteUpdateAsync(
            setters => setters
                .SetProperty(task => task.DeletedAt, _ => now)
                .SetProperty(task => task.UpdatedAt, _ => now),
            cancellationToken);
    }
}
