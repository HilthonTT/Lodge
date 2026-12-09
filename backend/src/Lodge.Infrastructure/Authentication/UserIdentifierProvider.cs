using Lodge.Application.Abstractions.Authentication;
using Microsoft.AspNetCore.Http;

namespace Lodge.Infrastructure.Authentication;

/// <summary>
/// Reads the authenticated user's identifier (<c>userId</c> claim) and session (<c>sid</c> claim) from the current
/// request.
/// </summary>
internal sealed class UserIdentifierProvider(IHttpContextAccessor httpContextAccessor) : IUserIdentifierProvider
{
    public Guid UserId
    {
        get
        {
            string? userIdClaim = httpContextAccessor.HttpContext?.User.FindFirst(JwtProvider.UserIdClaim)?.Value;

            return Guid.TryParse(userIdClaim, out Guid userId)
                ? userId
                : throw new InvalidOperationException("The current request is not authenticated.");
        }
    }

    public Guid? SessionId =>
        Guid.TryParse(httpContextAccessor.HttpContext?.User.FindFirst(JwtProvider.SessionIdClaim)?.Value, out Guid sessionId)
            ? sessionId
            : null;
}
