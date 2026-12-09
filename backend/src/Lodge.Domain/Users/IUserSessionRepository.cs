namespace Lodge.Domain.Users;

/// <summary>
/// Represents the <see cref="UserSession"/> repository.
/// </summary>
public interface IUserSessionRepository
{
    Task<UserSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the session whose current refresh token has the specified hash (revoked and expired sessions included).
    /// </summary>
    Task<UserSession?> GetByRefreshTokenHashAsync(string refreshTokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the user's sessions that are neither revoked nor expired.
    /// </summary>
    Task<List<UserSession>> GetActiveByUserIdAsync(Guid userId, DateTime utcNow, CancellationToken cancellationToken = default);

    void Insert(UserSession session);
}
