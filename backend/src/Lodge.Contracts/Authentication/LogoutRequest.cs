namespace Lodge.Contracts.Authentication;

/// <summary>
/// Signs out a session.
/// </summary>
/// <param name="RefreshToken">
/// The session's refresh token. When it is missing, the session of the access token (if any) is signed out.
/// </param>
public sealed record LogoutRequest(string? RefreshToken);
