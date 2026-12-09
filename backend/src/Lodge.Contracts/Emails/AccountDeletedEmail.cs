namespace Lodge.Contracts.Emails;

/// <summary>
/// Confirms that an account was deleted. Sent to the address the account had before it was anonymized.
/// </summary>
/// <param name="EmailTo">The email receiver.</param>
/// <param name="Name">The name.</param>
public sealed record AccountDeletedEmail(string EmailTo, string Name);
