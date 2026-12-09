namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A hosted experience in a data export.
/// </summary>
public sealed record DataExportExperience(
    Guid Id,
    string Title,
    string City,
    string Country,
    decimal PricePerGuest,
    string Currency,
    bool IsListed,
    bool Deleted,
    DateTime CreatedOnUtc);
