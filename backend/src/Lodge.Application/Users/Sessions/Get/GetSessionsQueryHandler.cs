using System.Data;
using Dapper;
using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Contracts.Users;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Users.Sessions.Get;

internal sealed class GetSessionsQueryHandler(
    IDbConnectionFactory factory,
    IUserIdentifierProvider userIdentifierProvider,
    IDateTimeProvider dateTimeProvider) : IQueryHandler<GetSessionsQuery, List<SessionResponse>>
{
    public async Task<Result<List<SessionResponse>>> Handle(GetSessionsQuery request, CancellationToken cancellationToken)
    {
        const string sql =
            """
            SELECT
                s.id AS Id,
                s.user_agent AS UserAgent,
                s.ip_address AS IpAddress,
                s.created_on_utc AS CreatedOnUtc,
                s.last_used_on_utc AS LastUsedOnUtc,
                s.expires_on_utc AS ExpiresOnUtc
            FROM user_sessions s
            WHERE s.user_id = @UserId AND s.revoked_on_utc IS NULL AND s.expires_on_utc > @UtcNow
            ORDER BY s.last_used_on_utc DESC, s.id
            """;

        using IDbConnection connection = await factory.GetOpenConnectionAsync(cancellationToken);

        IEnumerable<SessionRow> rows = await connection.QueryAsync<SessionRow>(
            sql,
            new { userIdentifierProvider.UserId, dateTimeProvider.UtcNow });

        Guid? currentSessionId = userIdentifierProvider.SessionId;

        return rows
            .Select(row => new SessionResponse(
                row.Id,
                DeviceDescriber.Describe(row.UserAgent),
                row.UserAgent,
                row.IpAddress,
                row.CreatedOnUtc,
                row.LastUsedOnUtc,
                row.ExpiresOnUtc,
                row.Id == currentSessionId))
            .ToList();
    }

    private sealed class SessionRow
    {
        public Guid Id { get; init; }

        public string? UserAgent { get; init; }

        public string? IpAddress { get; init; }

        public DateTime CreatedOnUtc { get; init; }

        public DateTime LastUsedOnUtc { get; init; }

        public DateTime ExpiresOnUtc { get; init; }
    }
}
