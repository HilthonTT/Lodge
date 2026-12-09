using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Authentication.Sessions;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Users.Sessions.RevokeOthers;

internal sealed class RevokeOtherSessionsCommandHandler(
    IUserIdentifierProvider userIdentifierProvider,
    ISessionService sessionService) : ICommandHandler<RevokeOtherSessionsCommand>
{
    public async Task<Result> Handle(RevokeOtherSessionsCommand request, CancellationToken cancellationToken)
    {
        await sessionService.RevokeAllAsync(
            userIdentifierProvider.UserId,
            userIdentifierProvider.SessionId,
            cancellationToken);

        return Result.Success();
    }
}
