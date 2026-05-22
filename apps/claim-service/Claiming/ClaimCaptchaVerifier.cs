using System.Net;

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
/// Milestone 4 verifier that records explicit stub audit fields until Aliyun is wired in Milestone 5.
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
            "Milestone 4 captcha stub accepted a non-empty captcha_verify_param; real Aliyun verification is planned for Milestone 5."));
    }
}
