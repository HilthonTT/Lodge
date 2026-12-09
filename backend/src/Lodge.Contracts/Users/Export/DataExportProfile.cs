namespace Lodge.Contracts.Users.Export;

/// <summary>
/// The account and profile in a data export.
/// </summary>
public sealed record DataExportProfile(
    Guid Id,
    string Email,
    string FirstName,
    string LastName,
    string? Bio,
    string Role,
    DateTime CreatedOnUtc,
    DateTime? EmailVerifiedOnUtc,
    bool HasPassword,
    bool TwoFactorEnabled,
    bool IsSuperhost,
    string? AvatarUrl,
    List<DataExportExternalLogin> ExternalLogins);
