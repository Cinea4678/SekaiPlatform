namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Captures Redis connection settings reserved for later claiming queue implementation.
/// </summary>
internal sealed class ClaimRedisOptions
{
    /// <summary>
    /// Configuration section name for Redis settings under connection strings.
    /// </summary>
    public const string SectionName = "ConnectionStrings";

    /// <summary>
    /// Gets or sets the Redis connection string used by future claim queue code.
    /// </summary>
    public string Redis { get; set; } = "localhost:6379";
}
