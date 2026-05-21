using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Context;
using SekaiPlatform.Shared.Web.Responses;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Maps internal Claim Service endpoints used by API Service claiming proxies.
/// </summary>
internal static class ClaimingEndpoints
{
    /// <summary>
    /// Registers internal claiming endpoints for Milestone 2 service skeleton delivery.
    /// </summary>
    public static IEndpointRouteBuilder MapClaimingEndpoints(this IEndpointRouteBuilder app)
    {
        Secure(
            app.MapGet("/internal/claiming/server-time", () =>
            {
                return Results.Json(new ClaimServerTimeResponse(DateTimeOffset.UtcNow));
            }),
            SekaiInternalAuthDefaults.ClaimTasksReadScope);

        Secure(
            app.MapGet("/internal/claiming/captcha/config", (IOptions<ClaimCaptchaOptions> options) =>
            {
                var value = options.Value;
                return Results.Json(new ClaimCaptchaConfigResponse(
                    value.Provider,
                    value.Region,
                    value.Prefix,
                    value.SceneId,
                    value.ScriptUrl,
                    value.Mode));
            }),
            SekaiInternalAuthDefaults.ClaimCaptchaConfigReadScope);

        Secure(
            app.MapGet("/internal/claiming/tasks", NotImplemented),
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        Secure(
            app.MapGet("/internal/claiming/tasks/{claimTaskId:long}", (
                long claimTaskId,
                ICurrentRequestContextAccessor contextAccessor) => NotImplemented(contextAccessor)),
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        Secure(
            app.MapPost("/internal/claiming/tasks/{claimTaskId:long}/claim", (
                long claimTaskId,
                ICurrentRequestContextAccessor contextAccessor) => NotImplemented(contextAccessor)),
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope);
        Secure(
            app.MapGet("/internal/claiming/my-assignments", NotImplemented),
            SekaiInternalAuthDefaults.ClaimAssignmentsReadScope);
        Secure(
            app.MapGet("/internal/claiming/attempts", NotImplemented),
            SekaiInternalAuthDefaults.ClaimAttemptsReadScope);
        Secure(
            app.MapPost("/internal/claiming/admin/tasks", NotImplemented),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapPatch("/internal/claiming/admin/tasks/{claimTaskId:long}", (
                long claimTaskId,
                ICurrentRequestContextAccessor contextAccessor) => NotImplemented(contextAccessor)),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapPost("/internal/claiming/admin/tasks/{claimTaskId:long}/publish", (
                long claimTaskId,
                ICurrentRequestContextAccessor contextAccessor) => NotImplemented(contextAccessor)),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapPost("/internal/claiming/admin/tasks/{claimTaskId:long}/cancel", (
                long claimTaskId,
                ICurrentRequestContextAccessor contextAccessor) => NotImplemented(contextAccessor)),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapGet("/internal/claiming/admin/attempts", NotImplemented),
            SekaiInternalAuthDefaults.ClaimAttemptsAuditReadScope);

        return app;
    }

    /// <summary>
    /// Applies Claim Service internal authorization requirements to one endpoint.
    /// </summary>
    private static void Secure(RouteHandlerBuilder builder, string scope)
    {
        builder.RequireInternalAuthorization(
            scope,
            [SekaiInternalAuthDefaults.ApiServiceActor],
            requireSubject: true,
            requireTenant: true);
    }

    private static IResult NotImplemented(ICurrentRequestContextAccessor contextAccessor)
    {
        return Results.Json(
            new ErrorResponse("抢活业务接口尚未实现。", contextAccessor.GetCurrent().TraceId),
            statusCode: StatusCodes.Status501NotImplemented);
    }
}

/// <summary>
/// Response containing Claim Service time for frontend countdown calibration.
/// </summary>
internal sealed record ClaimServerTimeResponse(
    [property: JsonPropertyName("server_time")] DateTimeOffset ServerTime);

/// <summary>
/// Response containing public Aliyun captcha settings for frontend initialization.
/// </summary>
internal sealed record ClaimCaptchaConfigResponse(
    [property: JsonPropertyName("provider")] string Provider,
    [property: JsonPropertyName("region")] string Region,
    [property: JsonPropertyName("prefix")] string Prefix,
    [property: JsonPropertyName("scene_id")] string SceneId,
    [property: JsonPropertyName("script_url")] string ScriptUrl,
    [property: JsonPropertyName("mode")] string Mode);
