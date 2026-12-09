using System.Text;
using Lodge.Application.Abstractions.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Lodge.Infrastructure.Authentication;

/// <summary>
/// Configures JWT bearer validation from the validated <see cref="JwtOptions"/>. Access tokens of revoked sessions
/// (<c>sid</c> claim, see <see cref="IRevokedSessionStore"/>) are rejected.
/// </summary>
internal sealed partial class ConfigureJwtBearerOptions(IOptions<JwtOptions> jwtOptions) : IConfigureNamedOptions<JwtBearerOptions>
{
    internal static readonly TimeSpan AllowedClockSkew = TimeSpan.FromSeconds(30);

    public const string HubsPath = "/hubs";

    public const string HubAccessTokenQueryKey = "access_token";

    public void Configure(string? name, JwtBearerOptions options) => Configure(options);

    public void Configure(JwtBearerOptions options)
    {
        JwtOptions jwt = jwtOptions.Value;

        // Browsers cannot send headers with WebSocket (and Server-Sent Events) requests, so the SignalR hubs accept the
        // access token in the "access_token" query string. Only under /hubs: everywhere else the header is required.
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                string? accessToken = context.Request.Query[HubAccessTokenQueryKey];

                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments(HubsPath))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            },
            OnTokenValidated = RejectRevokedSessionAsync,
        };

        // Keep the raw claim names ("userId", "email", "role", ...) instead of mapping them to WS-* URIs.
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SecurityKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = AllowedClockSkew,
            NameClaimType = JwtProvider.NameClaim,
            RoleClaimType = JwtProvider.RoleClaim,
        };
    }

    private static async Task RejectRevokedSessionAsync(TokenValidatedContext context)
    {
        if (!Guid.TryParse(context.Principal?.FindFirst(JwtProvider.SessionIdClaim)?.Value, out Guid sessionId))
        {
            return;
        }

        IServiceProvider services = context.HttpContext.RequestServices;

        try
        {
            if (await services.GetRequiredService<IRevokedSessionStore>().IsRevokedAsync(
                    sessionId,
                    context.HttpContext.RequestAborted))
            {
                context.Fail("The session has been revoked.");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The revocation list is an extra safeguard: when the cache is unavailable, the token is accepted until
            // it expires rather than failing every request.
            LogRevocationCheckFailed(
                services.GetRequiredService<ILogger<ConfigureJwtBearerOptions>>(),
                exception,
                sessionId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not check whether session {SessionId} is revoked")]
    private static partial void LogRevocationCheckFailed(ILogger logger, Exception exception, Guid sessionId);
}
