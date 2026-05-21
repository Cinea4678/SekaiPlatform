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
            app.MapPost("/internal/claiming/tasks/{claimTaskId:long}/claim", (
                long claimTaskId,
                ICurrentRequestContextAccessor contextAccessor) => NotImplemented(contextAccessor)),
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
            app.MapGet("/internal/claiming/attempts", NotImplemented),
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
        return ClaimingEndpointResults.Error(
            contextAccessor,
            StatusCodes.Status501NotImplemented,
            "抢活业务接口尚未实现。");
    }
}
