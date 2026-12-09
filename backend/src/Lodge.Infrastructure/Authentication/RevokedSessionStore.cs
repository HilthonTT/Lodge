using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Caching;
using Microsoft.Extensions.Options;

namespace Lodge.Infrastructure.Authentication;

/// <summary>
/// Keeps the ids of revoked sessions in Redis for as long as their access tokens can still be valid (the access token
/// lifetime plus the clock skew), so the set stays small.
/// </summary>
internal sealed class RevokedSessionStore(ICacheService cacheService, IOptions<JwtOptions> jwtOptions) : IRevokedSessionStore
{
    public async Task AddAsync(IEnumerable<Guid> sessionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionIds);

        TimeSpan expiration = TimeSpan.FromMinutes(jwtOptions.Value.TokenExpirationInMinutes) +
                              ConfigureJwtBearerOptions.AllowedClockSkew +
                              TimeSpan.FromMinutes(1);

        foreach (Guid sessionId in sessionIds)
        {
            await cacheService.SetAsync(Key(sessionId), true, expiration, cancellationToken);
        }
    }

    public async Task<bool> IsRevokedAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        await cacheService.GetAsync<bool>(Key(sessionId), cancellationToken);

    private static string Key(Guid sessionId) => $"revoked-session:{sessionId}";
}
