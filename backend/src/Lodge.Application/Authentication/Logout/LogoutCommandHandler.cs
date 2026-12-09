using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Authentication.Sessions;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;

namespace Lodge.Application.Authentication.Logout;

internal sealed class LogoutCommandHandler(
    ISessionService sessionService,
    IUserSessionRepository sessionRepository,
    IUserIdentifierProvider userIdentifierProvider) : ICommandHandler<LogoutCommand>
{
    public async Task<Result> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        // Possessing the refresh token proves the right to end its session, so an expired access token is fine.
        UserSession? session = await sessionService.FindByRefreshTokenAsync(request.RefreshToken, cancellationToken);

        if (session is null && userIdentifierProvider.SessionId is Guid currentSessionId)
        {
            session = await sessionRepository.GetByIdAsync(currentSessionId, cancellationToken);
        }

        if (session is not null && !session.IsRevoked)
        {
            await sessionService.RevokeAsync([session], cancellationToken);
        }

        return Result.Success();
    }
}
