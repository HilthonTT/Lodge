namespace Lodge.Contracts.Users;

/// <summary>
/// Confirms the deletion of the current user's account.
/// </summary>
/// <param name="Password">The current password. Required when the account has a password.</param>
/// <param name="Code">The 6-digit code of the authenticator app. Required when two-factor authentication is on.</param>
/// <param name="Confirmation">
/// For accounts without a password (social login only): the account's e-mail address, typed in to confirm.
/// </param>
public sealed record DeleteAccountRequest(string? Password, string? Code, string? Confirmation);
