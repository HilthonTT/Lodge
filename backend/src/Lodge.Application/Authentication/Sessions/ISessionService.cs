using Lodge.Contracts.Authentication;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;

namespace Lodge.Application.Authentication.Sessions;

/// <summary>
/// Creates, refreshes and revokes sign-in sessions (refresh tokens).
/// </summary>
public interface ISessionService
{
    /// <summary>
    /// Starts a session for a user who has just signed in (password, two-factor, social login or registration) and
    /// returns its tokens. The session is saved with the current unit of work.
    /// </summary>
    TokenResponse Start(User user);

    /// <summary>
    /// Rotates the refresh token of an active session and issues a new access token.
    /// Fails with <c>Authentication.InvalidRefreshToken</c> when the token is unknown, already rotated, revoked or expired.
    /// </summary>
    Task<Result<TokenResponse>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the session of a refresh token (revoked and expired ones included), or null.
    /// </summary>
    Task<UserSession?> FindByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the sessions. Their access tokens are rejected from now on as well.
    /// </summary>
    Task RevokeAsync(IReadOnlyCollection<UserSession> sessions, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every active session of the user, except <paramref name="exceptSessionId"/>.
    /// </summary>
    /// <returns>The number of revoked sessions.</returns>
    Task<int> RevokeAllAsync(Guid userId, Guid? exceptSessionId, CancellationToken cancellationToken = default);
}
