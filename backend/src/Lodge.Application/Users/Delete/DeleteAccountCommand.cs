using Lodge.Application.Abstractions.Messaging;

namespace Lodge.Application.Users.Delete;

/// <summary>
/// Deletes the current user's account (see <see cref="DeleteAccountCommandHandler"/>).
/// </summary>
/// <param name="Password">The current password; required when the account has one.</param>
/// <param name="Code">A TOTP code; required when two-factor authentication is enabled.</param>
/// <param name="Confirmation">For accounts without a password: the account's e-mail address.</param>
public sealed record DeleteAccountCommand(string? Password, string? Code, string? Confirmation) : ICommand;
