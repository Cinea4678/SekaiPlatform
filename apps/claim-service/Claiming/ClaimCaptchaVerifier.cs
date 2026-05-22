using System.Net;
using AlibabaCloud.TeaUtil.Models;
using Microsoft.Extensions.Options;
using Tea;
using AliyunCaptchaClient = AlibabaCloud.SDK.Captcha20230305.Client;
using AliyunCaptchaRequest = AlibabaCloud.SDK.Captcha20230305.Models.VerifyIntelligentCaptchaRequest;
using AliyunOpenApiConfig = AlibabaCloud.OpenApiClient.Models.Config;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Verifies the captcha evidence attached to a queued claim attempt.
/// </summary>
internal interface IClaimCaptchaVerifier
{
    /// <summary>
    /// Verifies one attempt before role assignment decisions are made.
    /// </summary>
    Task<ClaimCaptchaVerificationResult> VerifyAsync(
        ClaimCaptchaVerificationInput input,
        CancellationToken cancellationToken);
}

/// <summary>
/// Captcha evidence and request context available to the verifier.
/// </summary>
/// <param name="AttemptId">The persisted claim attempt identifier.</param>
/// <param name="TenantId">The tenant that owns the claim attempt.</param>
/// <param name="TaskId">The task being claimed.</param>
/// <param name="UserId">The user submitting the claim attempt.</param>
/// <param name="CaptchaVerifyParam">Raw captcha callback parameter kept out of PostgreSQL and API responses.</param>
/// <param name="ClientIp">Trusted client IP forwarded by API Service when available.</param>
/// <param name="TraceId">Request trace identifier for audit diagnostics.</param>
internal sealed record ClaimCaptchaVerificationInput(
    long AttemptId,
    long TenantId,
    long TaskId,
    long UserId,
    string? CaptchaVerifyParam,
    IPAddress? ClientIp,
    string? TraceId);

/// <summary>
/// Result returned by a captcha verifier and persisted into claim audit fields.
/// </summary>
internal sealed record ClaimCaptchaVerificationResult(
    bool Succeeded,
    string? RequestId,
    string? Code,
    string? VerifyCode,
    string? CertifyId,
    string DiagnosticSummary);

/// <summary>
/// Calls Aliyun Captcha and returns a normalized response for the claiming verifier.
/// </summary>
internal interface IAliyunCaptchaGateway
{
    /// <summary>
    /// Verifies one raw captcha callback parameter against the configured Aliyun scene.
    /// </summary>
    Task<AliyunCaptchaGatewayResult> VerifyAsync(
        string captchaVerifyParam,
        string sceneId,
        CancellationToken cancellationToken);
}

/// <summary>
/// Normalized Aliyun verification response fields stored in claim audit data.
/// </summary>
internal sealed record AliyunCaptchaGatewayResult(
    bool? Success,
    string? RequestId,
    string? Code,
    string? Message,
    bool? VerifyResult,
    string? VerifyCode,
    string? CertifyId);

/// <summary>
/// Aliyun SDK-backed gateway for Captcha 2.0 <c>VerifyIntelligentCaptcha</c>.
/// </summary>
internal sealed class AliyunCaptchaSdkGateway : IAliyunCaptchaGateway
{
    private readonly AliyunCaptchaClient client;
    private readonly int timeoutMilliseconds;

    /// <summary>
    /// Creates a gateway from configured Aliyun AccessKey and endpoint settings.
    /// </summary>
    public AliyunCaptchaSdkGateway(IOptions<ClaimCaptchaOptions> options)
    {
        var value = options.Value;
        ValidateAliyunOptions(value);
        timeoutMilliseconds = value.BoundedRequestTimeoutMilliseconds;
        client = new AliyunCaptchaClient(new AliyunOpenApiConfig
        {
            AccessKeyId = value.AccessKeyId,
            AccessKeySecret = value.AccessKeySecret,
            Endpoint = value.Endpoint,
            RegionId = ResolveRegionId(value.Region),
            ReadTimeout = timeoutMilliseconds,
            ConnectTimeout = timeoutMilliseconds
        });
    }

    /// <inheritdoc />
    public async Task<AliyunCaptchaGatewayResult> VerifyAsync(
        string captchaVerifyParam,
        string sceneId,
        CancellationToken cancellationToken)
    {
        var request = new AliyunCaptchaRequest
        {
            CaptchaVerifyParam = captchaVerifyParam,
            SceneId = sceneId
        };
        var runtime = new RuntimeOptions
        {
            Autoretry = false,
            MaxAttempts = 1,
            ReadTimeout = timeoutMilliseconds,
            ConnectTimeout = timeoutMilliseconds
        };

        var response = await client.VerifyIntelligentCaptchaWithOptionsAsync(request, runtime)
            .WaitAsync(cancellationToken);
        var body = response.Body;
        return new AliyunCaptchaGatewayResult(
            body?.Success,
            body?.RequestId,
            body?.Code,
            body?.Message,
            body?.Result?.VerifyResult,
            body?.Result?.VerifyCode,
            body?.Result?.CertifyId);
    }

    private static void ValidateAliyunOptions(ClaimCaptchaOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.AccessKeyId))
        {
            throw new InvalidOperationException("Captcha:AccessKeyId is required when Captcha:VerifierProvider is aliyun.");
        }

        if (string.IsNullOrWhiteSpace(options.AccessKeySecret))
        {
            throw new InvalidOperationException("Captcha:AccessKeySecret is required when Captcha:VerifierProvider is aliyun.");
        }

        if (string.IsNullOrWhiteSpace(options.SceneId))
        {
            throw new InvalidOperationException("Captcha:SceneId is required when Captcha:VerifierProvider is aliyun.");
        }

        if (string.IsNullOrWhiteSpace(options.Endpoint))
        {
            throw new InvalidOperationException("Captcha:Endpoint is required when Captcha:VerifierProvider is aliyun.");
        }

        if (string.IsNullOrWhiteSpace(options.EKey))
        {
            throw new InvalidOperationException("Captcha:EKey is required when Captcha:VerifierProvider is aliyun.");
        }
    }

    private static string ResolveRegionId(string region)
    {
        return region.Equals("sgp", StringComparison.OrdinalIgnoreCase)
            ? "ap-southeast-1"
            : "cn-shanghai";
    }
}

/// <summary>
/// Verifies claim captcha evidence through Aliyun Captcha 2.0.
/// </summary>
internal sealed class AliyunCaptchaVerifier(
    IAliyunCaptchaGateway gateway,
    IOptions<ClaimCaptchaOptions> options,
    ILogger<AliyunCaptchaVerifier> logger) : IClaimCaptchaVerifier
{
    /// <inheritdoc />
    public async Task<ClaimCaptchaVerificationResult> VerifyAsync(
        ClaimCaptchaVerificationInput input,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.CaptchaVerifyParam))
        {
            return new ClaimCaptchaVerificationResult(
                false,
                null,
                "CAPTCHA_PARAM_MISSING",
                null,
                null,
                "Aliyun captcha verification skipped because captcha_verify_param was unavailable to the consumer.");
        }

        try
        {
            var response = await gateway.VerifyAsync(
                input.CaptchaVerifyParam,
                options.Value.SceneId,
                cancellationToken);
            var succeeded = response.Success == true && response.VerifyResult == true;
            return new ClaimCaptchaVerificationResult(
                succeeded,
                response.RequestId,
                response.Code,
                response.VerifyCode,
                response.CertifyId,
                BuildDiagnosticSummary(succeeded, response));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (TeaException exception)
        {
            logger.LogWarning(
                exception,
                "Aliyun captcha verification failed with SDK error for attempt {AttemptId}.",
                input.AttemptId);
            return new ClaimCaptchaVerificationResult(
                false,
                TryReadTeaData(exception, "RequestId"),
                string.IsNullOrWhiteSpace(exception.Code) ? "ALIYUN_SDK_ERROR" : exception.Code,
                null,
                null,
                $"Aliyun captcha SDK error; code={SafeValue(exception.Code)}, status={exception.StatusCode}.");
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Aliyun captcha verification failed before receiving a service response for attempt {AttemptId}.",
                input.AttemptId);
            return new ClaimCaptchaVerificationResult(
                false,
                null,
                "ALIYUN_SDK_EXCEPTION",
                null,
                null,
                $"Aliyun captcha verification request failed before receiving a service response; exception={exception.GetType().Name}.");
        }
    }

    private static string BuildDiagnosticSummary(bool succeeded, AliyunCaptchaGatewayResult response)
    {
        if (succeeded)
        {
            return $"Aliyun captcha verification passed; code={SafeValue(response.Code)}, verify_code={SafeValue(response.VerifyCode)}.";
        }

        return $"Aliyun captcha verification failed; code={SafeValue(response.Code)}, verify_code={SafeValue(response.VerifyCode)}, success={response.Success}, verify_result={response.VerifyResult}.";
    }

    private static string SafeValue(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? "none" : value;
    }

    private static string? TryReadTeaData(TeaException exception, string key)
    {
        return exception.DataResult is not null && exception.DataResult.TryGetValue(key, out var value)
            ? value?.ToString()
            : null;
    }
}

/// <summary>
/// Local and test verifier that records explicit stub audit fields without calling Aliyun.
/// </summary>
internal sealed class M4StubClaimCaptchaVerifier : IClaimCaptchaVerifier
{
    /// <inheritdoc />
    public Task<ClaimCaptchaVerificationResult> VerifyAsync(
        ClaimCaptchaVerificationInput input,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input.CaptchaVerifyParam))
        {
            return Task.FromResult(new ClaimCaptchaVerificationResult(
                false,
                "m4-stub-request",
                "M4_STUB_MISSING_PARAM",
                "M4_STUB",
                "m4-stub-certify",
                "Milestone 4 captcha stub rejected because captcha_verify_param was unavailable to the consumer."));
        }

        return Task.FromResult(new ClaimCaptchaVerificationResult(
            true,
            "m4-stub-request",
            "M4_STUB_ACCEPTED",
            "M4_STUB",
            "m4-stub-certify",
            "Local captcha stub accepted a non-empty captcha_verify_param; production should use Captcha:VerifierProvider=aliyun."));
    }
}
