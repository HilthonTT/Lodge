using Lodge.Application.Abstractions.Messaging;

namespace Lodge.Application.Users.Sessions.RevokeOthers;

/// <summary>
/// Signs out every session of the current user except the one making the request. When the access token has no
/// session (tokens issued before sessions existed), every session is signed out.
/// </summary>
public sealed record RevokeOtherSessionsCommand : ICommand;
