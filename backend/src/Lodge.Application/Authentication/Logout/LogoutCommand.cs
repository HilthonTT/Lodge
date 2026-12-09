using Lodge.Application.Abstractions.Messaging;

namespace Lodge.Application.Authentication.Logout;

/// <summary>
/// Signs out a session: the one of the refresh token, or else the one of the caller's access token. Unknown or
/// already revoked sessions are ignored, so signing out always succeeds.
/// </summary>
/// <param name="RefreshToken">The session's refresh token, or null.</param>
public sealed record LogoutCommand(string? RefreshToken) : ICommand;
