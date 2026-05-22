using Microsoft.EntityFrameworkCore;
using SekaiPlatform.Database;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Coordinates PostgreSQL advisory locks shared by claiming task mutations and claim decisions.
/// </summary>
internal static class ClaimingAdvisoryLocks
{
    private const int TaskLockNamespace = 0x434C4D51;

    /// <summary>
    /// Acquires a transaction-scoped lock for one tenant task so state changes and claim decisions serialize.
    /// </summary>
    public static async Task AcquireTaskLockAsync(
        SekaiPlatformDbContext dbContext,
        long tenantId,
        long taskId,
        CancellationToken cancellationToken)
    {
        var tenantPart = ToAdvisoryLockPart(tenantId);
        var taskPart = ToAdvisoryLockPart(taskId);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock({tenantPart}, {taskPart + TaskLockNamespace})",
            cancellationToken);
    }

    private static int ToAdvisoryLockPart(long value)
    {
        return unchecked((int)(value ^ (value >> 32)));
    }
}
