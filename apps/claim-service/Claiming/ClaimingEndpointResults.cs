using SekaiPlatform.Shared.Web.Context;
using SekaiPlatform.Shared.Web.Responses;

namespace SekaiPlatform.ClaimService.Claiming;

/// <summary>
/// Creates trace-aware HTTP results for Claim Service endpoints.
/// </summary>
internal static class ClaimingEndpointResults
{
    /// <summary>
    /// Creates a standard JSON error response using the current request trace identifier.
    /// </summary>
    public static IResult Error(
        ICurrentRequestContextAccessor contextAccessor,
        int statusCode,
        string message)
    {
        return Results.Json(
            new ErrorResponse(message, contextAccessor.GetCurrent().TraceId),
            statusCode: statusCode);
    }
}
