using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Authentication.Sessions;
using Lodge.Contracts.Authentication;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Authentication.RefreshToken;

internal sealed class RefreshTokenCommandHandler(ISessionService sessionService)
    : ICommandHandler<RefreshTokenCommand, TokenResponse>
{
    public Task<Result<TokenResponse>> Handle(RefreshTokenCommand request, CancellationToken cancellationToken) =>
        sessionService.RefreshAsync(request.RefreshToken, cancellationToken);
}
