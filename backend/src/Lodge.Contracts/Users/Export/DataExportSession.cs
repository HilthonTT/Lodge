namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A session (signed-in device) in a data export.
/// </summary>
public sealed record DataExportSession(
    Guid Id,
    string? UserAgent,
    string? IpAddress,
    DateTime CreatedOnUtc,
    DateTime LastUsedOnUtc,
    DateTime ExpiresOnUtc,
    DateTime? RevokedOnUtc);
