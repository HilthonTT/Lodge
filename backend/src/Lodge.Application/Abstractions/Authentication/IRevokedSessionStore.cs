namespace Lodge.Application.Abstractions.Authentication;

/// <summary>
/// Remembers recently revoked sessions for the lifetime of an access token, so that access tokens of a revoked
/// session (the <c>sid</c> claim) are rejected right away instead of working until they expire.
/// </summary>
public interface IRevokedSessionStore
{
    /// <summary>
    /// Marks the sessions as revoked.
    /// </summary>
    Task AddAsync(IEnumerable<Guid> sessionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a value indicating whether the session was revoked while its access tokens may still be valid.
    /// </summary>
    Task<bool> IsRevokedAsync(Guid sessionId, CancellationToken cancellationToken = default);
}
