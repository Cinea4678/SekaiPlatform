using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Queue abstraction used by HTTP claim submission and the single claiming consumer.
/// </summary>
internal interface IClaimAttemptQueue
{
    /// <summary>
    /// Enqueues a persisted pending attempt for serialized backend decision.
    /// </summary>
    Task EnqueueAsync(long attemptId, string? captchaVerifyParam, CancellationToken cancellationToken);

    /// <summary>
    /// Attempts to move the next pending attempt into processing ownership.
    /// </summary>
    Task<ClaimQueuedAttempt?> TryDequeueAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Acknowledges that the consumer finished processing the queued attempt.
    /// </summary>
    Task AcknowledgeAsync(ClaimQueuedAttempt item, CancellationToken cancellationToken);

    /// <summary>
    /// Moves a processing item back to pending after a transient processing failure.
    /// </summary>
    Task RequeueAsync(ClaimQueuedAttempt item, string diagnostic, CancellationToken cancellationToken);

    /// <summary>
    /// Requeues stale in-flight items left behind by a previous consumer run.
    /// </summary>
    Task RecoverProcessingAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Waits briefly for new work before the consumer polls again.
    /// </summary>
    Task WaitForWorkAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>
/// Describes one attempt item held by the claiming queue.
/// </summary>
/// <param name="AttemptId">The persisted claim attempt identifier.</param>
/// <param name="CaptchaVerifyParam">Raw captcha evidence kept only in the transient queue envelope.</param>
/// <param name="ProcessingAttempts">Number of times this queue item has been picked for processing.</param>
/// <param name="RawValue">The queue payload used when acknowledging Redis processing rows.</param>
internal sealed record ClaimQueuedAttempt(
    long AttemptId,
    string? CaptchaVerifyParam,
    int ProcessingAttempts,
    string RawValue);

/// <summary>
/// Redis List implementation of the claiming queue used outside tests.
/// </summary>
internal sealed class RedisClaimAttemptQueue : IClaimAttemptQueue
{
    private const string PendingListKey = "claiming:attempts:pending";
    private const string ProcessingListKey = "claiming:attempts:processing";
    private const string WakeupChannel = "claiming:attempts:wakeup";
    private static readonly RedisChannel Channel = RedisChannel.Literal(WakeupChannel);
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    private readonly IDatabase database;
    private readonly ISubscriber subscriber;
    private readonly SemaphoreSlim wakeup = new(0);

    /// <summary>
    /// Creates a Redis-backed queue using the shared Redis connection multiplexer.
    /// </summary>
    public RedisClaimAttemptQueue(IConnectionMultiplexer connectionMultiplexer)
    {
        database = connectionMultiplexer.GetDatabase();
        subscriber = connectionMultiplexer.GetSubscriber();
        subscriber.Subscribe(Channel, (_, _) => ReleaseWakeup());
    }

    /// <inheritdoc />
    public async Task EnqueueAsync(long attemptId, string? captchaVerifyParam, CancellationToken cancellationToken)
    {
        var payload = SerializePayload(attemptId, captchaVerifyParam, 0);
        await database.ListRightPushAsync(PendingListKey, payload);
        await subscriber.PublishAsync(Channel, RedisValue.EmptyString);
        ReleaseWakeup();
    }

    /// <inheritdoc />
    public async Task<ClaimQueuedAttempt?> TryDequeueAsync(CancellationToken cancellationToken)
    {
        var value = await database.ListMoveAsync(
            PendingListKey,
            ProcessingListKey,
            ListSide.Left,
            ListSide.Right);
        if (value.IsNullOrEmpty)
        {
            return null;
        }

        var raw = value.ToString();
        var payload = JsonSerializer.Deserialize<ClaimQueuePayload>(raw, SerializerOptions);
        return payload is null
            ? null
            : new ClaimQueuedAttempt(
                payload.AttemptId,
                payload.CaptchaVerifyParam,
                payload.ProcessingAttempts,
                raw);
    }

    /// <inheritdoc />
    public async Task AcknowledgeAsync(ClaimQueuedAttempt item, CancellationToken cancellationToken)
    {
        await database.ListRemoveAsync(ProcessingListKey, item.RawValue, 1);
    }

    /// <inheritdoc />
    public async Task RequeueAsync(ClaimQueuedAttempt item, string diagnostic, CancellationToken cancellationToken)
    {
        await database.ListRemoveAsync(ProcessingListKey, item.RawValue, 1);
        await database.ListLeftPushAsync(
            PendingListKey,
            SerializePayload(item.AttemptId, item.CaptchaVerifyParam, item.ProcessingAttempts + 1));
        await subscriber.PublishAsync(Channel, RedisValue.EmptyString);
        ReleaseWakeup();
    }

    /// <inheritdoc />
    public async Task RecoverProcessingAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var value = await database.ListMoveAsync(
                ProcessingListKey,
                PendingListKey,
                ListSide.Left,
                ListSide.Left);
            if (value.IsNullOrEmpty)
            {
                return;
            }
        }
    }

    /// <inheritdoc />
    public async Task WaitForWorkAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await wakeup.WaitAsync(timeout, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void ReleaseWakeup()
    {
        if (wakeup.CurrentCount == 0)
        {
            wakeup.Release();
        }
    }

    private static string SerializePayload(long attemptId, string? captchaVerifyParam, int processingAttempts)
    {
        return JsonSerializer.Serialize(
            new ClaimQueuePayload(attemptId, captchaVerifyParam, processingAttempts),
            SerializerOptions);
    }

    private sealed record ClaimQueuePayload(
        long AttemptId,
        string? CaptchaVerifyParam,
        int ProcessingAttempts);
}

/// <summary>
/// In-memory queue implementation used by integration tests to avoid a Redis dependency.
/// </summary>
internal sealed class InMemoryClaimAttemptQueue : IClaimAttemptQueue
{
    private readonly Channel<ClaimQueuedAttempt> channel = Channel.CreateUnbounded<ClaimQueuedAttempt>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });
    private readonly ConcurrentDictionary<string, ClaimQueuedAttempt> processing = new();

    /// <inheritdoc />
    public async Task EnqueueAsync(long attemptId, string? captchaVerifyParam, CancellationToken cancellationToken)
    {
        var item = CreateItem(attemptId, captchaVerifyParam, 0);
        await channel.Writer.WriteAsync(item, cancellationToken);
    }

    /// <inheritdoc />
    public Task<ClaimQueuedAttempt?> TryDequeueAsync(CancellationToken cancellationToken)
    {
        if (!channel.Reader.TryRead(out var item))
        {
            return Task.FromResult<ClaimQueuedAttempt?>(null);
        }

        processing[item.RawValue] = item;
        return Task.FromResult<ClaimQueuedAttempt?>(item);
    }

    /// <inheritdoc />
    public Task AcknowledgeAsync(ClaimQueuedAttempt item, CancellationToken cancellationToken)
    {
        processing.TryRemove(item.RawValue, out _);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task RequeueAsync(ClaimQueuedAttempt item, string diagnostic, CancellationToken cancellationToken)
    {
        processing.TryRemove(item.RawValue, out _);
        await channel.Writer.WriteAsync(
            CreateItem(item.AttemptId, item.CaptchaVerifyParam, item.ProcessingAttempts + 1),
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task RecoverProcessingAsync(CancellationToken cancellationToken)
    {
        foreach (var item in processing.Values.OrderBy(item => item.AttemptId))
        {
            await channel.Writer.WriteAsync(item, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task WaitForWorkAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        try
        {
            await channel.Reader.WaitToReadAsync(linkedCts.Token);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
        }
    }

    private static ClaimQueuedAttempt CreateItem(long attemptId, string? captchaVerifyParam, int processingAttempts)
    {
        var rawValue = string.Concat(
            attemptId.ToString(CultureInfo.InvariantCulture),
            ":",
            processingAttempts.ToString(CultureInfo.InvariantCulture),
            ":",
            Guid.NewGuid().ToString("N"));
        return new ClaimQueuedAttempt(attemptId, captchaVerifyParam, processingAttempts, rawValue);
    }
}
