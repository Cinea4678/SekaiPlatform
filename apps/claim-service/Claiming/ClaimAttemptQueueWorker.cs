using Microsoft.Extensions.Options;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Runs the single consumer that serializes queued claim attempts.
/// </summary>
internal sealed class ClaimAttemptQueueWorker(
    IClaimAttemptQueue queue,
    ClaimAttemptCompletionRegistry completionRegistry,
    IServiceScopeFactory scopeFactory,
    IOptions<ClaimQueueOptions> options,
    ILogger<ClaimAttemptQueueWorker> logger) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var item = await queue.TryDequeueAsync(stoppingToken);
                if (item is null)
                {
                    await queue.WaitForWorkAsync(options.Value.PollInterval, stoppingToken);
                    continue;
                }

                await ProcessItemAsync(item, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Claim attempt queue polling failed.");
                await Task.Delay(options.Value.PollInterval, stoppingToken);
            }
        }
    }

    private async Task RecoverAsync(CancellationToken stoppingToken)
    {
        try
        {
            await queue.RecoverProcessingAsync(stoppingToken);
            await using var scope = scopeFactory.CreateAsyncScope();
            var claimService = scope.ServiceProvider.GetRequiredService<ClaimingClaimApplicationService>();
            await claimService.EnqueuePersistedPendingAttemptsAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Claim attempt queue recovery failed.");
        }
    }

    private async Task ProcessItemAsync(ClaimQueuedAttempt item, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var claimService = scope.ServiceProvider.GetRequiredService<ClaimingClaimApplicationService>();
            var decision = await claimService.DecideAttemptAsync(
                item.AttemptId,
                item.CaptchaVerifyParam,
                stoppingToken);
            if (decision.ShouldRequeue)
            {
                await queue.RequeueAsync(item, "等待更早到达的抢活请求先处理。", stoppingToken);
                return;
            }

            if (decision.ProcessedAttemptId is not null && decision.Response is not null)
            {
                completionRegistry.Complete(decision.ProcessedAttemptId.Value, decision.Response);
            }

            await queue.AcknowledgeAsync(item, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Claim attempt processing failed. attempt_id:{AttemptId} processing_attempts:{ProcessingAttempts}",
                item.AttemptId,
                item.ProcessingAttempts + 1);
            if (item.ProcessingAttempts + 1 < options.Value.BoundedMaxProcessingAttempts)
            {
                await queue.RequeueAsync(item, exception.GetType().Name, stoppingToken);
                await Task.Delay(options.Value.PollInterval, stoppingToken);
                return;
            }

            await using var scope = scopeFactory.CreateAsyncScope();
            var claimService = scope.ServiceProvider.GetRequiredService<ClaimingClaimApplicationService>();
            var response = await claimService.FinalizeProcessingFailureAsync(
                item.AttemptId,
                "抢活处理多次失败，系统已将本次请求失败关闭。",
                stoppingToken);
            if (response is not null)
            {
                completionRegistry.Complete(item.AttemptId, response);
            }

            await queue.AcknowledgeAsync(item, stoppingToken);
        }
    }
}
