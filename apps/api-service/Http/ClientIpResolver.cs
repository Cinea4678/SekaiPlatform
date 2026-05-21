using System.Net;

/// <summary>
/// Resolves the platform client IP used by API Service rate limits and trusted internal forwarding.
/// </summary>
internal static class ClientIpResolver
{
    private const string UnknownClientIpPartition = "unknown";

    /// <summary>
    /// Gets a stable rate-limit partition key from the CDN-provided client IP when available.
    /// </summary>
    public static string GetRateLimitPartitionKey(HttpContext httpContext)
    {
        return TryResolve(httpContext, out var clientIp)
            ? clientIp
            : UnknownClientIpPartition;
    }

    /// <summary>
    /// Resolves the normalized client IP from trusted <c>X-Forwarded-For</c> or the remote connection.
    /// </summary>
    public static bool TryResolve(HttpContext httpContext, out string clientIp)
    {
        if (TryGetForwardedForClientIp(httpContext, out clientIp))
        {
            return true;
        }

        var remoteIpAddress = httpContext.Connection.RemoteIpAddress;
        if (remoteIpAddress is null)
        {
            clientIp = "";
            return false;
        }

        clientIp = NormalizeIpAddress(remoteIpAddress);
        return true;
    }

    private static bool TryGetForwardedForClientIp(HttpContext httpContext, out string clientIp)
    {
        var forwardedFor = httpContext.Request.Headers["X-Forwarded-For"].ToString();
        if (string.IsNullOrWhiteSpace(forwardedFor))
        {
            clientIp = "";
            return false;
        }

        foreach (var part in forwardedFor.Split(','))
        {
            var candidate = part.Trim();
            if (candidate.Length == 0)
            {
                continue;
            }

            if (IPAddress.TryParse(candidate, out var ipAddress))
            {
                clientIp = NormalizeIpAddress(ipAddress);
                return true;
            }

            clientIp = "";
            return false;
        }

        clientIp = "";
        return false;
    }

    private static string NormalizeIpAddress(IPAddress ipAddress)
    {
        return ipAddress.IsIPv4MappedToIPv6
            ? ipAddress.MapToIPv4().ToString()
            : ipAddress.ToString();
    }
}
