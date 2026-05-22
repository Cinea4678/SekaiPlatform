using Microsoft.Extensions.Options;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Validates captcha configuration before Claim Service starts accepting requests.
/// </summary>
internal sealed class ClaimCaptchaOptionsValidator : IValidateOptions<ClaimCaptchaOptions>
{
    private const int AesKeyLengthBytes = 32;

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ClaimCaptchaOptions options)
    {
        var failures = new List<string>();
        ValidateFrontendContract(options, failures);
        ValidateVerifierProvider(options, failures);
        ValidateEncryptedSceneId(options, failures);
        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }

    private static void ValidateFrontendContract(ClaimCaptchaOptions options, List<string> failures)
    {
        if (!string.Equals(options.Provider, "aliyun", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("Captcha:Provider must be aliyun.");
        }

        if (options.Region is not ("cn" or "sgp"))
        {
            failures.Add("Captcha:Region must be cn or sgp.");
        }

        if (string.IsNullOrWhiteSpace(options.Prefix))
        {
            failures.Add("Captcha:Prefix is required.");
        }

        if (string.IsNullOrWhiteSpace(options.SceneId))
        {
            failures.Add("Captcha:SceneId is required.");
        }

        if (options.Mode != "popup")
        {
            failures.Add("Captcha:Mode must be popup for claiming.");
        }

        if (!Uri.TryCreate(options.ScriptUrl, UriKind.Absolute, out var scriptUri)
            || !string.Equals(scriptUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("Captcha:ScriptUrl must be an absolute HTTPS URL.");
        }

        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            failures.Add("Captcha:Endpoint is required.");
        }
        else if (options.Region == "cn" && !options.Endpoint.Contains("cn-shanghai", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("Captcha:Endpoint must target cn-shanghai when Captcha:Region is cn.");
        }
        else if (options.Region == "sgp" && !options.Endpoint.Contains("ap-southeast-1", StringComparison.OrdinalIgnoreCase))
        {
            failures.Add("Captcha:Endpoint must target ap-southeast-1 when Captcha:Region is sgp.");
        }
    }

    private static void ValidateVerifierProvider(ClaimCaptchaOptions options, List<string> failures)
    {
        var verifierProvider = options.VerifierProvider.ToLowerInvariant();
        if (verifierProvider is not "m4-stub" and not "aliyun")
        {
            failures.Add("Captcha:VerifierProvider must be m4-stub or aliyun.");
            return;
        }

        if (verifierProvider != "aliyun")
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(options.AccessKeyId))
        {
            failures.Add("Captcha:AccessKeyId is required when Captcha:VerifierProvider is aliyun.");
        }

        if (string.IsNullOrWhiteSpace(options.AccessKeySecret))
        {
            failures.Add("Captcha:AccessKeySecret is required when Captcha:VerifierProvider is aliyun.");
        }

        if (string.IsNullOrWhiteSpace(options.EKey))
        {
            failures.Add("Captcha:EKey is required when Captcha:VerifierProvider is aliyun.");
        }
    }

    private static void ValidateEncryptedSceneId(ClaimCaptchaOptions options, List<string> failures)
    {
        if (options.EncryptedSceneIdTtlSeconds is < 1 or > 86400)
        {
            failures.Add("Captcha:EncryptedSceneIdTtlSeconds must be between 1 and 86400.");
        }

        if (!string.IsNullOrWhiteSpace(options.EKey) && !IsValidEKey(options.EKey))
        {
            failures.Add("Captcha:EKey must be a Base64-encoded 32-byte AES key.");
        }
    }

    private static bool IsValidEKey(string eKey)
    {
        try
        {
            return Convert.FromBase64String(eKey).Length == AesKeyLengthBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
