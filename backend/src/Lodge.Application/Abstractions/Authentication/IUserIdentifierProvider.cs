namespace Lodge.Application.Abstractions.Authentication;

/// <summary>
/// Represents the user identifier provider interface.
/// </summary>
public interface IUserIdentifierProvider
{
    /// <summary>
    /// Gets the authenticated user identifier
    /// </summary>
    Guid UserId { get; }

    /// <summary>
    /// Gets the session of the current access token (the <c>sid</c> claim), or null when the request is not
    /// authenticated or the token has no session.
    /// </summary>
    Guid? SessionId { get; }
}
