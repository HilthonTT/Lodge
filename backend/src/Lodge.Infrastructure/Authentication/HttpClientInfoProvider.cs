using Lodge.Application.Abstractions.Authentication;
using Microsoft.AspNetCore.Http;

namespace Lodge.Infrastructure.Authentication;

/// <summary>
/// Reads the User-Agent header and the client IP address of the current request. Behind the gateway the connection
/// comes from the proxy, so the address it forwarded (the last <c>X-Forwarded-For</c> entry, which the gateway itself
/// added) is used. The values are only shown to the user in their list of signed-in devices.
/// </summary>
internal sealed class HttpClientInfoProvider(IHttpContextAccessor httpContextAccessor) : IClientInfoProvider
{
    private const string ForwardedForHeader = "X-Forwarded-For";

    public ClientInfo GetClientInfo()
    {
        HttpContext? httpContext = httpContextAccessor.HttpContext;

        if (httpContext is null)
        {
            return new ClientInfo(null, null);
        }

        string? userAgent = httpContext.Request.Headers.UserAgent.ToString();

        string? forwardedFor = httpContext.Request.Headers[ForwardedForHeader]
            .ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault();

        string? ipAddress = forwardedFor ?? httpContext.Connection.RemoteIpAddress?.ToString();

        return new ClientInfo(
            string.IsNullOrWhiteSpace(userAgent) ? null : userAgent,
            string.IsNullOrWhiteSpace(ipAddress) ? null : ipAddress);
    }
}
