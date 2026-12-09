using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Cryptography;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Core.Errors;
using Lodge.Application.Core.Exceptions;
using Lodge.Contracts.Authentication;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;
using Microsoft.Extensions.Options;

namespace Lodge.Application.Authentication.Sessions;

/// <summary>
/// Refresh tokens are random, URL-safe strings; only their SHA-256 hash is stored, on the session.
/// </summary>
internal sealed class SessionService(
    IUserSessionRepository sessionRepository,
    IUserRepository userRepository,
    IJwtProvider jwtProvider,
    IClientInfoProvider clientInfoProvider,
    IRevokedSessionStore revokedSessionStore,
    IUnitOfWork unitOfWork,
    IDateTimeProvider dateTimeProvider,
    IOptions<SessionOptions> options) : ISessionService
{
    public TokenResponse Start(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        string refreshToken = SecureTokens.GenerateUrlSafeToken();
        ClientInfo client = clientInfoProvider.GetClientInfo();

        var session = UserSession.Create(
            user.Id,
            SecureTokens.Hash(refreshToken),
            client.UserAgent,
            client.IpAddress,
            dateTimeProvider.UtcNow,
            options.Value.RefreshTokenLifetime);

        sessionRepository.Insert(session);

        return Issue(user, session, refreshToken);
    }

    public async Task<Result<TokenResponse>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
    {
        UserSession? session = await FindByRefreshTokenAsync(refreshToken, cancellationToken);

        DateTime utcNow = dateTimeProvider.UtcNow;

        if (session is null || !session.IsActive(utcNow))
        {
            return Result.Failure<TokenResponse>(SessionErrors.InvalidRefreshToken);
        }

        // Deleted users are not found, and their sessions are revoked anyway.
        User? user = await userRepository.GetByIdAsync(session.UserId, cancellationToken);

        if (user is null)
        {
            return Result.Failure<TokenResponse>(SessionErrors.InvalidRefreshToken);
        }

        string newRefreshToken = SecureTokens.GenerateUrlSafeToken();

        Result rotated = session.Rotate(
            SecureTokens.Hash(newRefreshToken),
            clientInfoProvider.GetClientInfo().IpAddress,
            utcNow,
            options.Value.RefreshTokenLifetime);

        if (rotated.IsFailure)
        {
            return Result.Failure<TokenResponse>(SessionErrors.InvalidRefreshToken);
        }

        try
        {
            // The session's concurrency token (xmin) makes a concurrent refresh with the same token fail, so a refresh
            // token is never redeemed twice.
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            return Result.Failure<TokenResponse>(SessionErrors.InvalidRefreshToken);
        }

        return Issue(user, session, newRefreshToken);
    }

    public Task<UserSession?> FindByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(refreshToken)
            ? Task.FromResult<UserSession?>(null)
            : sessionRepository.GetByRefreshTokenHashAsync(SecureTokens.Hash(refreshToken.Trim()), cancellationToken);

    public async Task RevokeAsync(IReadOnlyCollection<UserSession> sessions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessions);

        if (sessions.Count == 0)
        {
            return;
        }

        DateTime utcNow = dateTimeProvider.UtcNow;

        foreach (UserSession session in sessions)
        {
            session.Revoke(utcNow);
        }

        await revokedSessionStore.AddAsync(sessions.Select(session => session.Id), cancellationToken);
    }

    public async Task<int> RevokeAllAsync(Guid userId, Guid? exceptSessionId, CancellationToken cancellationToken = default)
    {
        List<UserSession> sessions = await sessionRepository.GetActiveByUserIdAsync(
            userId,
            dateTimeProvider.UtcNow,
            cancellationToken);

        List<UserSession> revoked = sessions.FindAll(session => session.Id != exceptSessionId);

        await RevokeAsync(revoked, cancellationToken);

        return revoked.Count;
    }

    private TokenResponse Issue(User user, UserSession session, string refreshToken)
    {
        AccessToken accessToken = jwtProvider.Create(user, session.Id);

        return new TokenResponse(accessToken.Token, refreshToken, accessToken.ExpiresOnUtc);
    }
}
