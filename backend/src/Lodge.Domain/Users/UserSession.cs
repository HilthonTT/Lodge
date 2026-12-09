using Lodge.Domain.Core.Guards;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Domain.Users;

/// <summary>
/// A signed-in device (browser). Every login creates a session; its identifier travels in the access token as the
/// <c>sid</c> claim. The session holds the current refresh token, of which only the SHA-256 hash is stored. Refreshing
/// rotates the token within the same session and extends its (sliding) expiry.
/// </summary>
public sealed class UserSession : Entity
{
    /// <summary>
    /// The maximum stored length of <see cref="UserAgent"/>; longer values are truncated.
    /// </summary>
    public const int UserAgentMaxLength = 512;

    /// <summary>
    /// The maximum stored length of <see cref="IpAddress"/> (an IPv6 address is at most 45 characters).
    /// </summary>
    public const int IpAddressMaxLength = 64;

    private UserSession(
        Guid id,
        Guid userId,
        string refreshTokenHash,
        string? userAgent,
        string? ipAddress,
        DateTime utcNow,
        DateTime expiresOnUtc)
        : base(id)
    {
        UserId = userId;
        RefreshTokenHash = refreshTokenHash;
        UserAgent = userAgent;
        IpAddress = ipAddress;
        CreatedOnUtc = utcNow;
        LastUsedOnUtc = utcNow;
        ExpiresOnUtc = expiresOnUtc;
    }

    private UserSession()
    {
    }

    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the lower-case hex SHA-256 hash of the current refresh token.
    /// </summary>
    public string RefreshTokenHash { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the User-Agent header of the request that signed in (informational).
    /// </summary>
    public string? UserAgent { get; private set; }

    /// <summary>
    /// Gets the client IP address of the request that last signed in or refreshed (informational).
    /// </summary>
    public string? IpAddress { get; private set; }

    public DateTime CreatedOnUtc { get; private set; }

    /// <summary>
    /// Gets when the session last signed in or refreshed its tokens.
    /// </summary>
    public DateTime LastUsedOnUtc { get; private set; }

    /// <summary>
    /// Gets when the refresh token expires (sliding: every refresh extends it).
    /// </summary>
    public DateTime ExpiresOnUtc { get; private set; }

    public DateTime? RevokedOnUtc { get; private set; }

    public bool IsRevoked => RevokedOnUtc is not null;

    public static UserSession Create(
        Guid userId,
        string refreshTokenHash,
        string? userAgent,
        string? ipAddress,
        DateTime utcNow,
        TimeSpan lifetime)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("The user identifier is required.", nameof(userId));
        }

        Ensure.NotNullOrEmpty(refreshTokenHash);
        EnsurePositive(lifetime);

        return new UserSession(
            Guid.NewGuid(),
            userId,
            refreshTokenHash,
            Truncate(userAgent, UserAgentMaxLength),
            Truncate(ipAddress, IpAddressMaxLength),
            utcNow,
            utcNow.Add(lifetime));
    }

    /// <summary>
    /// Gets a value indicating whether the session can still be used (not revoked and not expired).
    /// </summary>
    public bool IsActive(DateTime utcNow) => RevokedOnUtc is null && utcNow < ExpiresOnUtc;

    /// <summary>
    /// Replaces the refresh token (the previous one stops working) and extends the expiry.
    /// </summary>
    public Result Rotate(string refreshTokenHash, string? ipAddress, DateTime utcNow, TimeSpan lifetime)
    {
        Ensure.NotNullOrEmpty(refreshTokenHash);
        EnsurePositive(lifetime);

        if (!IsActive(utcNow))
        {
            return Result.Failure(UserSessionErrors.Inactive);
        }

        RefreshTokenHash = refreshTokenHash;
        LastUsedOnUtc = utcNow;
        ExpiresOnUtc = utcNow.Add(lifetime);

        if (!string.IsNullOrWhiteSpace(ipAddress))
        {
            IpAddress = Truncate(ipAddress, IpAddressMaxLength);
        }

        return Result.Success();
    }

    /// <summary>
    /// Revokes the session. Does nothing when it is already revoked.
    /// </summary>
    public void Revoke(DateTime utcNow) => RevokedOnUtc ??= utcNow;

    private static void EnsurePositive(TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(lifetime), lifetime, "The lifetime must be positive.");
        }
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string trimmed = value.Trim();

        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
