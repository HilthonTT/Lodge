using Lodge.Application.Authentication.RefreshToken;
using Lodge.Contracts.Authentication;
using Lodge.Domain.Core.Primitives;
using Lodge.Presentation.Extensions;
using Lodge.Presentation.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Lodge.Presentation.Endpoints.Authentication;

/// <summary>
/// Exchanges a refresh token for new tokens (<c>{ token, refreshToken, expiresOnUtc }</c>). The refresh token is
/// rotated: the old one stops working. Anonymous, so it also works once the access token has expired.
/// </summary>
internal sealed class RefreshToken : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("authentication/refresh-token", async (
            RefreshTokenRequest request,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            Result<TokenResponse> result = await sender.Send(
                new RefreshTokenCommand(request.RefreshToken),
                cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        })
        .WithTags(Tags.Authentication)
        .AllowAnonymous();
    }
}
