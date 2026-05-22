namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Captures Aliyun captcha settings that are safe for the frontend initialization contract.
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
    /// Gets or sets the server-side verifier implementation. Milestone 4 uses <c>m4-stub</c>.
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
}
