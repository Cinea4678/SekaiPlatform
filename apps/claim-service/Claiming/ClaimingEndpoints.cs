using Microsoft.Extensions.Options;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Context;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Maps internal Claim Service endpoints used by API Service claiming proxies.
/// </summary>
internal static class ClaimingEndpoints
{
    /// <summary>
    /// Registers internal claiming endpoints for service-time, captcha, task, and later claim flows.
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
            app.MapGet("/internal/claiming/captcha/config", (
                IOptions<ClaimCaptchaOptions> options,
                ClaimCaptchaSceneIdEncryptor sceneIdEncryptor) =>
            {
                var value = options.Value;
                var encryptedSceneId = sceneIdEncryptor.TryCreate();
                return Results.Json(new ClaimCaptchaConfigResponse(
                    value.Provider,
                    value.Region,
                    value.Prefix,
                    value.SceneId,
                    value.ScriptUrl,
                    value.Mode,
                    encryptedSceneId?.Value,
                    encryptedSceneId?.ExpiresAt));
            }),
            SekaiInternalAuthDefaults.ClaimCaptchaConfigReadScope);

        Secure(
            app.MapGet("/internal/claiming/tasks", async Task<IResult> (
                HttpContext httpContext,
                ClaimingTaskApplicationService taskService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                if (!ClaimingQueryReader.TryReadTaskListQuery(httpContext, out var query, out var error))
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        error);
                }

                return await taskService.ListTasksAsync(query, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        Secure(
            app.MapGet("/internal/claiming/tasks/{claimTaskId:long}", async Task<IResult> (
                long claimTaskId,
                ClaimingTaskApplicationService taskService,
                CancellationToken cancellationToken) =>
            {
                return await taskService.GetTaskAsync(claimTaskId, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        Secure(
            app.MapPost("/internal/claiming/tasks/{claimTaskId:long}/claim", async Task<IResult> (
                long claimTaskId,
                HttpContext httpContext,
                ClaimingClaimApplicationService claimService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                var request = await ClaimSubmitRequest.ReadAsync(httpContext.Request.Body, cancellationToken);
                if (request is null)
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        "请求体无效。");
                }

                return await claimService.SubmitClaimAsync(
                    claimTaskId,
                    request,
                    httpContext,
                    cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope);
        Secure(
            app.MapGet("/internal/claiming/my-assignments", async Task<IResult> (
                HttpContext httpContext,
                ClaimingTaskApplicationService taskService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                if (!ClaimingQueryReader.TryReadMyAssignmentsQuery(httpContext, out var query))
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        "分页参数无效。");
                }

                return await taskService.ListMyAssignmentsAsync(query, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimAssignmentsReadScope);
        Secure(
            app.MapGet("/internal/claiming/attempts", async Task<IResult> (
                HttpContext httpContext,
                ClaimingAttemptQueryService attemptService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                if (!ClaimingQueryReader.TryReadAttemptListQuery(httpContext, out var query, out var error))
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        error);
                }

                return await attemptService.ListPublicAttemptsAsync(query, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimAttemptsReadScope);
        Secure(
            app.MapPost("/internal/claiming/admin/tasks", async Task<IResult> (
                HttpContext httpContext,
                ClaimingTaskApplicationService taskService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                var request = await ClaimTaskCreateRequest.ReadAsync(httpContext.Request.Body, cancellationToken);
                if (request is null)
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        "请求体无效。");
                }

                return await taskService.CreateTaskAsync(request, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapPatch("/internal/claiming/admin/tasks/{claimTaskId:long}", async Task<IResult> (
                long claimTaskId,
                HttpContext httpContext,
                ClaimingTaskApplicationService taskService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                var request = await ClaimTaskUpdateRequest.ReadAsync(httpContext.Request.Body, cancellationToken);
                if (request is null)
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        "请求体无效。");
                }

                return await taskService.UpdateTaskAsync(claimTaskId, request, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapPost("/internal/claiming/admin/tasks/{claimTaskId:long}/publish", async Task<IResult> (
                long claimTaskId,
                ClaimingTaskApplicationService taskService,
                CancellationToken cancellationToken) =>
            {
                return await taskService.PublishTaskAsync(claimTaskId, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapPost("/internal/claiming/admin/tasks/{claimTaskId:long}/cancel", async Task<IResult> (
                long claimTaskId,
                ClaimingTaskApplicationService taskService,
                CancellationToken cancellationToken) =>
            {
                return await taskService.CancelTaskAsync(claimTaskId, cancellationToken);
            }),
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        Secure(
            app.MapGet("/internal/claiming/admin/attempts", async Task<IResult> (
                HttpContext httpContext,
                ClaimingAttemptQueryService attemptService,
                ICurrentRequestContextAccessor contextAccessor,
                CancellationToken cancellationToken) =>
            {
                if (!ClaimingQueryReader.TryReadAttemptListQuery(httpContext, out var query, out var error))
                {
                    return ClaimingEndpointResults.Error(
                        contextAccessor,
                        StatusCodes.Status400BadRequest,
                        error);
                }

                return await attemptService.ListAuditAttemptsAsync(query, cancellationToken);
            }),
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

}
