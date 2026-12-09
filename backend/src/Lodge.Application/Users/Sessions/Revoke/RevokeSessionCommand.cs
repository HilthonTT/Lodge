using Lodge.Application.Abstractions.Messaging;

namespace Lodge.Application.Users.Sessions.Revoke;

/// <summary>
/// Signs out one of the current user's sessions (the current one included). Its refresh token stops working and its
/// access tokens are rejected.
/// </summary>
/// <param name="SessionId">The session identifier.</param>
public sealed record RevokeSessionCommand(Guid SessionId) : ICommand;
