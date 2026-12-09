namespace Lodge.Contracts.Users.Export;

/// <summary>
/// The host payout account in a data export.
/// </summary>
public sealed record DataExportPayoutAccount(string Status, bool PayoutsEnabled, DateTime CreatedOnUtc);
