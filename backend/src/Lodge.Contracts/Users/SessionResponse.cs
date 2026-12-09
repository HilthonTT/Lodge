namespace Lodge.Contracts.Users;

/// <summary>
/// A signed-in device of the current user.
/// </summary>
/// <param name="Id">The session identifier (the <c>sid</c> claim of its access tokens).</param>
/// <param name="Device">A short description derived from the user agent, e.g. <c>Chrome on Windows</c>.</param>
/// <param name="UserAgent">The raw User-Agent header of the sign-in, or null.</param>
/// <param name="IpAddress">The client IP address of the last sign-in or refresh, or null.</param>
/// <param name="CreatedOnUtc">When the user signed in.</param>
/// <param name="LastUsedOnUtc">When the session last signed in or refreshed its tokens.</param>
/// <param name="ExpiresOnUtc">When the session expires unless it is used again.</param>
/// <param name="IsCurrent">True for the session of the access token that made the request.</param>
public sealed record SessionResponse(
    Guid Id,
    string Device,
    string? UserAgent,
    string? IpAddress,
    DateTime CreatedOnUtc,
    DateTime LastUsedOnUtc,
    DateTime ExpiresOnUtc,
    bool IsCurrent);
