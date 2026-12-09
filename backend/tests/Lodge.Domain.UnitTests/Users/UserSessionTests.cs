using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;

namespace Lodge.Domain.UnitTests.Users;

public class UserSessionTests
{
    private static readonly DateTime UtcNow = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    [Fact]
    public void Create_Should_StartAnActiveSession()
    {
        var userId = Guid.NewGuid();

        var session = UserSession.Create(userId, "hash-1", "Mozilla/5.0", "203.0.113.7", UtcNow, Lifetime);

        session.Id.Should().NotBeEmpty();
        session.UserId.Should().Be(userId);
        session.RefreshTokenHash.Should().Be("hash-1");
        session.UserAgent.Should().Be("Mozilla/5.0");
        session.IpAddress.Should().Be("203.0.113.7");
        session.CreatedOnUtc.Should().Be(UtcNow);
        session.LastUsedOnUtc.Should().Be(UtcNow);
        session.ExpiresOnUtc.Should().Be(UtcNow + Lifetime);
        session.IsActive(UtcNow).Should().BeTrue();
    }

    [Fact]
    public void Create_Should_TruncateTheUserAgent_AndIgnoreBlankValues()
    {
        var session = UserSession.Create(Guid.NewGuid(), "hash", new string('a', 1000), "  ", UtcNow, Lifetime);

        session.UserAgent.Should().HaveLength(UserSession.UserAgentMaxLength);
        session.IpAddress.Should().BeNull();
    }

    [Fact]
    public void IsActive_Should_BeFalse_OnceExpired()
    {
        var session = UserSession.Create(Guid.NewGuid(), "hash", null, null, UtcNow, Lifetime);

        session.IsActive(UtcNow + Lifetime).Should().BeFalse();
    }

    [Fact]
    public void Rotate_Should_ReplaceTheToken_AndExtendTheExpiry()
    {
        var session = UserSession.Create(Guid.NewGuid(), "hash-1", null, "203.0.113.7", UtcNow, Lifetime);
        DateTime later = UtcNow.AddDays(10);

        Result result = session.Rotate("hash-2", "198.51.100.1", later, Lifetime);

        result.IsSuccess.Should().BeTrue();
        session.RefreshTokenHash.Should().Be("hash-2");
        session.LastUsedOnUtc.Should().Be(later);
        session.ExpiresOnUtc.Should().Be(later + Lifetime);
        session.IpAddress.Should().Be("198.51.100.1");
        session.CreatedOnUtc.Should().Be(UtcNow);
    }

    [Fact]
    public void Rotate_Should_Fail_ForARevokedSession()
    {
        var session = UserSession.Create(Guid.NewGuid(), "hash-1", null, null, UtcNow, Lifetime);
        session.Revoke(UtcNow.AddMinutes(1));

        Result result = session.Rotate("hash-2", null, UtcNow.AddMinutes(2), Lifetime);

        result.Error.Should().Be(UserSessionErrors.Inactive);
        session.RefreshTokenHash.Should().Be("hash-1");
    }

    [Fact]
    public void Rotate_Should_Fail_ForAnExpiredSession()
    {
        var session = UserSession.Create(Guid.NewGuid(), "hash-1", null, null, UtcNow, Lifetime);

        Result result = session.Rotate("hash-2", null, UtcNow + Lifetime + TimeSpan.FromSeconds(1), Lifetime);

        result.IsFailure.Should().BeTrue();
    }

    [Fact]
    public void Revoke_Should_KeepTheFirstRevocationTime()
    {
        var session = UserSession.Create(Guid.NewGuid(), "hash", null, null, UtcNow, Lifetime);

        session.Revoke(UtcNow.AddMinutes(1));
        session.Revoke(UtcNow.AddMinutes(5));

        session.RevokedOnUtc.Should().Be(UtcNow.AddMinutes(1));
        session.IsRevoked.Should().BeTrue();
        session.IsActive(UtcNow.AddMinutes(2)).Should().BeFalse();
    }
}
