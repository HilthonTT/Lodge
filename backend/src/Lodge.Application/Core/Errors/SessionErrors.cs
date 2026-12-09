using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Core.Errors;

/// <summary>
/// Errors of sign-in sessions (refresh tokens, signed-in devices).
/// </summary>
public static class SessionErrors
{
    /// <summary>
    /// The refresh token is unknown, was already used (rotated), or its session was revoked or has expired. The client
    /// has to sign in again.
    /// </summary>
    public static readonly Error InvalidRefreshToken = Error.Problem(
        "Authentication.InvalidRefreshToken",
        "Your session has expired or was signed out. Please sign in again.");

    public static Error NotFound(Guid sessionId) => Error.NotFound(
        "Session.NotFound",
        $"The session with the Id = '{sessionId}' was not found.");
}
