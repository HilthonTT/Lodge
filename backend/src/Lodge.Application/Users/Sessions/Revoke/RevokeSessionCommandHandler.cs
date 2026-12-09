using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Authentication.Sessions;
using Lodge.Application.Core.Errors;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Users;

namespace Lodge.Application.Users.Sessions.Revoke;

internal sealed class RevokeSessionCommandHandler(
    IUserIdentifierProvider userIdentifierProvider,
    IUserSessionRepository sessionRepository,
    ISessionService sessionService,
    IDateTimeProvider dateTimeProvider) : ICommandHandler<RevokeSessionCommand>
{
    public async Task<Result> Handle(RevokeSessionCommand request, CancellationToken cancellationToken)
    {
        UserSession? session = await sessionRepository.GetByIdAsync(request.SessionId, cancellationToken);

        // Other users' sessions are "not found", so their existence is not revealed.
        if (session is null ||
            session.UserId != userIdentifierProvider.UserId ||
            !session.IsActive(dateTimeProvider.UtcNow))
        {
            return Result.Failure(SessionErrors.NotFound(request.SessionId));
        }

        await sessionService.RevokeAsync([session], cancellationToken);

        return Result.Success();
    }
}
