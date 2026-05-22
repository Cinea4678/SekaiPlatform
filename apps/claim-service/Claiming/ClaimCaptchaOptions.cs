namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Captures Aliyun captcha settings used by both frontend initialization and server-side verification.
/// </summary>
internal sealed class ClaimCaptchaOptions
{
    /// <summary>
    /// Configuration section name for captcha settings.
    /// </summary>
    public const string SectionName = "Captcha";

    /// <summary>
    /// Gets or sets the captcha provider identifier.
    /// </summary>
    public string Provider { get; set; } = "aliyun";

    /// <summary>
    /// Gets or sets the server-side verifier implementation.
    /// </summary>
    public string VerifierProvider { get; set; } = "m4-stub";

    /// <summary>
    /// Gets or sets the Aliyun captcha region exposed to the frontend.
    /// </summary>
    public string Region { get; set; } = "cn";

    /// <summary>
    /// Gets or sets the Aliyun captcha frontend prefix.
    /// </summary>
    public string Prefix { get; set; } = "replace-with-aliyun-captcha-prefix";

    /// <summary>
    /// Gets or sets the Aliyun captcha scene identifier.
    /// </summary>
    public string SceneId { get; set; } = "replace-with-aliyun-captcha-scene-id";

    /// <summary>
    /// Gets or sets the Aliyun server-side verification endpoint.
    /// </summary>
    public string Endpoint { get; set; } = "captcha.cn-shanghai.aliyuncs.com";

    /// <summary>
    /// Gets or sets the official Aliyun captcha browser script URL.
    /// </summary>
    public string ScriptUrl { get; set; } = "https://o.alicdn.com/captcha-frontend/aliyunCaptcha/AliyunCaptcha.js";

    /// <summary>
    /// Gets or sets the captcha display mode requested by the frontend.
    /// </summary>
    public string Mode { get; set; } = "popup";

    /// <summary>
    /// Gets or sets the RAM AccessKey ID used by the Aliyun server-side verifier.
    /// </summary>
    public string AccessKeyId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the RAM AccessKey secret used by the Aliyun server-side verifier.
    /// </summary>
    public string AccessKeySecret { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the server-side verification timeout.
    /// </summary>
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Gets or sets the Aliyun V3 encrypted mode key used only to generate encrypted scene IDs.
    /// </summary>
    public string EKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the encrypted scene ID lifetime in seconds.
    /// </summary>
    public int EncryptedSceneIdTtlSeconds { get; set; } = 300;

    /// <summary>
    /// Gets a bounded encrypted scene ID lifetime accepted by Aliyun V3 encrypted mode.
    /// </summary>
    public int BoundedEncryptedSceneIdTtlSeconds => Math.Clamp(EncryptedSceneIdTtlSeconds, 1, 86400);

    /// <summary>
    /// Gets a bounded SDK request timeout in milliseconds.
    /// </summary>
    public int BoundedRequestTimeoutMilliseconds
    {
        get
        {
            var timeout = RequestTimeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(3) : RequestTimeout;
            return (int)Math.Clamp(timeout.TotalMilliseconds, 1000, 30000);
        }
    }
}
