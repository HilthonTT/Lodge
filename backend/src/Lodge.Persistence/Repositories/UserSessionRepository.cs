using Lodge.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Lodge.Persistence.Repositories;

/// <summary>
/// Represents the <see cref="UserSession"/> repository.
/// </summary>
internal sealed class UserSessionRepository(LodgeDbContext context) : IUserSessionRepository
{
    public Task<UserSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        context.UserSessions.FirstOrDefaultAsync(session => session.Id == id, cancellationToken);

    public Task<UserSession?> GetByRefreshTokenHashAsync(
        string refreshTokenHash,
        CancellationToken cancellationToken = default) =>
        context.UserSessions.FirstOrDefaultAsync(
            session => session.RefreshTokenHash == refreshTokenHash,
            cancellationToken);

    public Task<List<UserSession>> GetActiveByUserIdAsync(
        Guid userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default) =>
        context.UserSessions
            .Where(session => session.UserId == userId &&
                              session.RevokedOnUtc == null &&
                              session.ExpiresOnUtc > utcNow)
            .ToListAsync(cancellationToken);

    public void Insert(UserSession session) => context.UserSessions.Add(session);
}
