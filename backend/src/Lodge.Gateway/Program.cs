using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// Per-client-IP fixed window. Note that server-side rendering (Next.js) calls the gateway from a single IP,
// so the limit must be generous enough for that client.
int permitLimit = builder.Configuration.GetValue("RateLimiting:PermitLimitPerMinute", 600);

// Sign-in, registration and password reset: few legitimate requests, and the target of password guessing. Browsers call
// them directly, so the frontend's server does not use up this budget (it only refreshes and revokes sessions).
int credentialsPermitLimit = builder.Configuration.GetValue("RateLimiting:CredentialsPermitLimitPerMinute", 20);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("per-ip", httpContext => PerIp(httpContext, permitLimit));
    options.AddPolicy("credentials", httpContext => PerIp(httpContext, credentialsPermitLimit));
});

// Behind a load balancer or TLS proxy every request comes from the same address, so the client's address and scheme must
// be read from X-Forwarded-*. Those headers can be forged and are therefore only believed from the configured proxies.
string[] knownProxies = builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [];
string[] knownNetworks = builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [];

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    foreach (string proxy in knownProxies)
    {
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    }

    foreach (string network in knownNetworks)
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

builder.Services.AddHealthChecks();

WebApplication app = builder.Build();

if (knownProxies.Length > 0 || knownNetworks.Length > 0)
{
    app.UseForwardedHeaders();
}

// SignalR (/hubs/**) has its own route and cluster (appsettings.json): WebSockets are proxied as-is, the route is
// exempt from rate limiting ("RateLimiterPolicy": "Disable": a connection is long-lived, and long polling would burn
// through the per-IP budget), and cookie-based session affinity keeps the negotiate and connect requests of a client on
// the same API instance (the Redis backplane fans events out across instances).
// CORS is intentionally handled by the API only: the gateway forwards preflight requests unchanged,
// and adding CORS here as well would produce duplicate Access-Control-* headers.
app.UseRateLimiter();

// The gateway's own liveness probe; /health is proxied to the API like every other path.
app.MapHealthChecks("/gateway/health");
app.MapReverseProxy();

await app.RunAsync();

static RateLimitPartition<string> PerIp(HttpContext httpContext, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });
