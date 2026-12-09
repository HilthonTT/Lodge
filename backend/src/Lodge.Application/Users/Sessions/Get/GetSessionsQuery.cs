using Lodge.Application.Abstractions.Messaging;
using Lodge.Contracts.Users;

namespace Lodge.Application.Users.Sessions.Get;

/// <summary>
/// Gets the current user's active sessions (signed-in devices), most recently used first.
/// </summary>
public sealed record GetSessionsQuery : IQuery<List<SessionResponse>>;
