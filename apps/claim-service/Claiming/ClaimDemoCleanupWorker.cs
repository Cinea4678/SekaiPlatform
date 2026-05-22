using SekaiPlatform.Database;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Periodically hides expired rolling Demo tasks without removing audit history.
/// </summary>
internal sealed class ClaimDemoCleanupWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ClaimDemoCleanupWorker> logger) : BackgroundService
{
    /// <summary>
    /// Runs Demo cleanup immediately at startup and then once per minute.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await CleanupOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(ClaimDemoMaintenance.CleanupInterval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }

                await CleanupOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
        }
    }

    private async Task CleanupOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<SekaiPlatformDbContext>();
            var deletedCount = await ClaimDemoMaintenance.SoftDeleteExpiredDemoTasksAsync(
                dbContext,
                DateTimeOffset.UtcNow,
                null,
                stoppingToken);
            if (deletedCount > 0)
            {
                logger.LogInformation("Soft-deleted {DeletedCount} expired Demo claiming tasks.", deletedCount);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to clean up expired Demo claiming tasks.");
        }
    }
}
