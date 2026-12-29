namespace Lodge.Domain.Users;

/// <summary>
/// Represents the password hash checker interfaces.
/// </summary>
public interface IPasswordHashChecker
{
    /// <summary>
    /// Checks if the specified password hash and the provided password hash match.
    /// </summary>
    /// <param name="passwordHash">The password hash.</param>
    /// <param name="providedPassword">The provided password hash.</param>
    /// <returns>True if the password hashes match, otherwise false.</returns>
    bool HashesMatch(string? passwordHash, string? providedPassword);

    /// <summary>
    /// Does the work of a password check without a stored hash. Used when there is no account (or no password) to
    /// check, so that the response time does not reveal which e-mail addresses are registered.
    /// </summary>
    /// <param name="providedPassword">The provided password.</param>
    void SimulateCheck(string? providedPassword);
}
