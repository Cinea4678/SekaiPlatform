namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Captures Claim Service queue settings for HTTP waits and Redis-backed processing.
/// </summary>
internal sealed class ClaimQueueOptions
{
    /// <summary>
    /// Configuration section name for claiming queue behavior.
    /// </summary>
    public const string SectionName = "ClaimQueue";

    /// <summary>
    /// Gets or sets the queue provider. Production uses <c>redis</c>; tests may use <c>memory</c>.
    /// </summary>
    public string Provider { get; set; } = "redis";

    /// <summary>
    /// Gets or sets the maximum time an HTTP claim request waits for the queued decision.
    /// </summary>
    public int HttpWaitTimeoutSeconds { get; set; } = 15;

    /// <summary>
    /// Gets or sets the short polling interval used when no Redis notification arrives.
    /// </summary>
    public int PollIntervalMilliseconds { get; set; } = 250;

    /// <summary>
    /// Gets or sets the maximum processing attempts before a queued claim is failed closed.
    /// </summary>
    public int MaxProcessingAttempts { get; set; } = 3;

    /// <summary>
    /// Gets whether Redis should back the claiming queue.
    /// </summary>
    public bool UseRedis => string.Equals(Provider, "redis", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the bounded HTTP wait timeout.
    /// </summary>
    public TimeSpan HttpWaitTimeout => TimeSpan.FromSeconds(Math.Clamp(HttpWaitTimeoutSeconds, 1, 60));

    /// <summary>
    /// Gets the bounded empty-queue wait interval.
    /// </summary>
    public TimeSpan PollInterval => TimeSpan.FromMilliseconds(Math.Clamp(PollIntervalMilliseconds, 50, 5_000));

    /// <summary>
    /// Gets the bounded processing retry limit for one queue item.
    /// </summary>
    public int BoundedMaxProcessingAttempts => Math.Clamp(MaxProcessingAttempts, 1, 10);
}
