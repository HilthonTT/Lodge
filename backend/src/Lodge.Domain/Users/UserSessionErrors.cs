using Lodge.Domain.Core.Primitives;

namespace Lodge.Domain.Users;

/// <summary>
/// Contains the <see cref="UserSession"/> domain errors.
/// </summary>
public static class UserSessionErrors
{
    public static readonly Error Inactive = Error.Problem(
        "Session.Inactive",
        "The session has expired or was signed out. Please sign in again.");
}
