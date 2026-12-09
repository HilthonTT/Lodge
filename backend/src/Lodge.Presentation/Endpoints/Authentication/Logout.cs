using Lodge.Application.Authentication.Logout;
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
/// Signs out the session of the refresh token in the body (or, without one, the session of the access token).
/// Always answers 204, also for unknown or already signed-out sessions.
/// </summary>
internal sealed class Logout : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost("authentication/logout", async (
            LogoutRequest? request,
            ISender sender,
            CancellationToken cancellationToken) =>
        {
            Result result = await sender.Send(new LogoutCommand(request?.RefreshToken), cancellationToken);

            return result.Match(Results.NoContent, CustomResults.Problem);
        })
        .WithTags(Tags.Authentication)
        .AllowAnonymous();
    }
}
