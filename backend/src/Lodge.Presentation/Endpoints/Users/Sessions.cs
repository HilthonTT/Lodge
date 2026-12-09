using Lodge.Application.Users.Sessions.Get;
using Lodge.Application.Users.Sessions.Revoke;
using Lodge.Application.Users.Sessions.RevokeOthers;
using Lodge.Contracts.Users;
using Lodge.Domain.Core.Primitives;
using Lodge.Presentation.Extensions;
using Lodge.Presentation.Infrastructure;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Lodge.Presentation.Endpoints.Users;

/// <summary>
/// The current user's signed-in devices (sessions). <c>isCurrent</c> marks the session of the calling access token.
/// </summary>
internal sealed class Sessions : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("users/me/sessions")
            .WithTags(Tags.Users)
            .RequireAuthorization();

        group.MapGet(string.Empty, async (ISender sender, CancellationToken cancellationToken) =>
        {
            Result<List<SessionResponse>> result = await sender.Send(new GetSessionsQuery(), cancellationToken);

            return result.Match(Results.Ok, CustomResults.Problem);
        });

        group.MapDelete("{sessionId:guid}", async (Guid sessionId, ISender sender, CancellationToken cancellationToken) =>
        {
            Result result = await sender.Send(new RevokeSessionCommand(sessionId), cancellationToken);

            return result.Match(Results.NoContent, CustomResults.Problem);
        });

        group.MapPost("revoke-others", async (ISender sender, CancellationToken cancellationToken) =>
        {
            Result result = await sender.Send(new RevokeOtherSessionsCommand(), cancellationToken);

            return result.Match(Results.NoContent, CustomResults.Problem);
        });
    }
}
