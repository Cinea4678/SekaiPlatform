using System.Globalization;
using System.Net.Http.Headers;
using Microsoft.EntityFrameworkCore;
using SekaiPlatform.Database;
using SekaiPlatform.Shared.Web.Auth;
using SekaiPlatform.Shared.Web.Context;
using SekaiPlatform.Shared.Web.Http;
using SekaiPlatform.Shared.Web.Responses;

/// <summary>
/// Maps API Service claiming endpoints that proxy frontend calls to Claim Service.
/// </summary>
internal static class ClaimingProxyEndpoints
{
    /// <summary>
    /// Registers public claiming and claiming administration proxy endpoints.
    /// </summary>
    public static IEndpointRouteBuilder MapClaimingProxyEndpoints(this IEndpointRouteBuilder app)
    {
        MapUserProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/server-time",
            "/internal/claiming/server-time",
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        MapUserProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/captcha/config",
            "/internal/claiming/captcha/config",
            SekaiInternalAuthDefaults.ClaimCaptchaConfigReadScope);
        MapUserProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/tasks",
            "/internal/claiming/tasks",
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        MapUserProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/tasks/{claimTaskId:long}",
            "/internal/claiming/tasks/{claimTaskId}",
            SekaiInternalAuthDefaults.ClaimTasksReadScope);
        MapUserProxy(
            app,
            HttpMethod.Post,
            "/api/claiming/tasks/{claimTaskId:long}/claim",
            "/internal/claiming/tasks/{claimTaskId}/claim",
            SekaiInternalAuthDefaults.ClaimAttemptsWriteScope)
            .RequireRateLimiting("claim-submit");
        MapUserProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/my-assignments",
            "/internal/claiming/my-assignments",
            SekaiInternalAuthDefaults.ClaimAssignmentsReadScope);
        MapUserProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/attempts",
            "/internal/claiming/attempts",
            SekaiInternalAuthDefaults.ClaimAttemptsReadScope);

        MapAdminProxy(
            app,
            HttpMethod.Post,
            "/api/claiming/admin/tasks",
            "/internal/claiming/admin/tasks",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        MapAdminProxy(
            app,
            HttpMethod.Patch,
            "/api/claiming/admin/tasks/{claimTaskId:long}",
            "/internal/claiming/admin/tasks/{claimTaskId}",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        MapAdminProxy(
            app,
            HttpMethod.Post,
            "/api/claiming/admin/tasks/{claimTaskId:long}/publish",
            "/internal/claiming/admin/tasks/{claimTaskId}/publish",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        MapAdminProxy(
            app,
            HttpMethod.Post,
            "/api/claiming/admin/tasks/{claimTaskId:long}/cancel",
            "/internal/claiming/admin/tasks/{claimTaskId}/cancel",
            SekaiInternalAuthDefaults.ClaimTasksWriteScope);
        MapAdminProxy(
            app,
            HttpMethod.Get,
            "/api/claiming/admin/attempts",
            "/internal/claiming/admin/attempts",
            SekaiInternalAuthDefaults.ClaimAttemptsAuditReadScope);

        return app;
    }

    /// <summary>
    /// Registers one tenant-scoped public proxy endpoint.
    /// </summary>
    private static RouteHandlerBuilder MapUserProxy(
        IEndpointRouteBuilder app,
        HttpMethod method,
        string publicPattern,
        string internalPathTemplate,
        string scope)
    {
        return app.MapMethods(
            publicPattern,
            [method.Method],
            async Task<IResult> (
                IHttpClientFactory httpClientFactory,
                SekaiInternalTokenIssuer internalTokenIssuer,
                ICurrentRequestContextAccessor contextAccessor,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                return await ProxyAsync(
                    httpClientFactory,
                    internalTokenIssuer,
                    contextAccessor.GetCurrent(),
                    method,
                    BuildInternalPath(httpContext, internalPathTemplate),
                    scope,
                    httpContext,
                    cancellationToken);
            }).RequireAuthorization(SekaiAuthorizationPolicies.TenantSelected);
    }

    /// <summary>
    /// Registers one tenant-admin-only proxy endpoint.
    /// </summary>
    private static RouteHandlerBuilder MapAdminProxy(
        IEndpointRouteBuilder app,
        HttpMethod method,
        string publicPattern,
        string internalPathTemplate,
        string scope)
    {
        return app.MapMethods(
            publicPattern,
            [method.Method],
            async Task<IResult> (
                SekaiPlatformDbContext dbContext,
                IHttpClientFactory httpClientFactory,
                SekaiInternalTokenIssuer internalTokenIssuer,
                ICurrentRequestContextAccessor contextAccessor,
                HttpContext httpContext,
                CancellationToken cancellationToken) =>
            {
                if (!await IsCurrentTenantAdminAsync(dbContext, contextAccessor, cancellationToken))
                {
                    return Error(contextAccessor, StatusCodes.Status403Forbidden, "无权访问。");
                }

                return await ProxyAsync(
                    httpClientFactory,
                    internalTokenIssuer,
                    contextAccessor.GetCurrent(),
                    method,
                    BuildInternalPath(httpContext, internalPathTemplate),
                    scope,
                    httpContext,
                    cancellationToken);
            }).RequireAuthorization(SekaiAuthorizationPolicies.TenantSelected);
    }

    /// <summary>
    /// Sends a request to Claim Service and forwards its response.
    /// </summary>
    private static async Task<IResult> ProxyAsync(
        IHttpClientFactory httpClientFactory,
        SekaiInternalTokenIssuer internalTokenIssuer,
        CurrentRequestContext requestContext,
        HttpMethod method,
        string path,
        string scope,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        using var response = await SendClaimServiceAsync(
            httpClientFactory,
            internalTokenIssuer,
            requestContext,
            method,
            path,
            scope,
            httpContext,
            cancellationToken);

        return await ForwardResponseAsync(response, cancellationToken);
    }

    /// <summary>
    /// Sends a request to Claim Service with the current user, tenant, trace, and client IP context.
    /// </summary>
    private static async Task<HttpResponseMessage> SendClaimServiceAsync(
        IHttpClientFactory httpClientFactory,
        SekaiInternalTokenIssuer internalTokenIssuer,
        CurrentRequestContext requestContext,
        HttpMethod method,
        string path,
        string scope,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(method, path);
        if (method.Method != HttpMethod.Get.Method && httpContext.Request.ContentLength is not 0)
        {
            request.Content = new StreamContent(httpContext.Request.Body);
            if (!string.IsNullOrWhiteSpace(httpContext.Request.ContentType)
                && MediaTypeHeaderValue.TryParse(httpContext.Request.ContentType, out var contentType))
            {
                request.Content.Headers.ContentType = contentType;
            }
        }

        if (ClientIpResolver.TryResolve(httpContext, out var clientIp))
        {
            SetHeader(request.Headers, SekaiHeaders.ClientIp, clientIp);
        }

        SetHeader(
            request.Headers,
            SekaiHeaders.ClaimReceivedAt,
            DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));

        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            internalTokenIssuer.Issue(
                SekaiInternalAuthDefaults.ClaimServiceActor,
                scope,
                requestContext.UserId,
                requestContext.TenantId));

        return await httpClientFactory
            .CreateClient("claim-service")
            .SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Checks whether the current request user can administer the selected tenant.
    /// </summary>
    private static async Task<bool> IsCurrentTenantAdminAsync(
        SekaiPlatformDbContext dbContext,
        ICurrentRequestContextAccessor contextAccessor,
        CancellationToken cancellationToken)
    {
        var context = contextAccessor.GetCurrent();
        if (context.UserId is null || context.TenantId is null)
        {
            return false;
        }

        var role = await dbContext.UserTenants
            .Where(item =>
                item.TenantId == context.TenantId.Value
                && item.UserId == context.UserId.Value
                && item.Status == UserTenantStatuses.Active)
            .Select(item => item.Role)
            .SingleOrDefaultAsync(cancellationToken);

        return role is UserTenantRoles.Admin or UserTenantRoles.SuperAdmin;
    }

    /// <summary>
    /// Builds an internal route from the public route values and query string.
    /// </summary>
    private static string BuildInternalPath(HttpContext httpContext, string internalPathTemplate)
    {
        var path = internalPathTemplate;
        foreach (var (key, value) in httpContext.Request.RouteValues)
        {
            var encodedValue = Uri.EscapeDataString(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
            path = path.Replace("{" + key + "}", encodedValue, StringComparison.Ordinal);
        }

        return path + httpContext.Request.QueryString;
    }

    /// <summary>
    /// Forwards an internal service response body, content type, and status code.
    /// </summary>
    private static async Task<IResult> ForwardResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
        return Results.Content(body, contentType, statusCode: (int)response.StatusCode);
    }

    private static IResult Error(
        ICurrentRequestContextAccessor contextAccessor,
        int statusCode,
        string message)
    {
        return Results.Json(
            new ErrorResponse(message, contextAccessor.GetCurrent().TraceId),
            statusCode: statusCode);
    }

    private static void SetHeader(HttpRequestHeaders headers, string name, string value)
    {
        headers.Remove(name);
        headers.TryAddWithoutValidation(name, value);
    }
}
