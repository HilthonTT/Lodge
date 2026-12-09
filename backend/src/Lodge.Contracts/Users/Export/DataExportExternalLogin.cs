namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A linked social login in a data export.
/// </summary>
public sealed record DataExportExternalLogin(string Provider, DateTime CreatedOnUtc);
