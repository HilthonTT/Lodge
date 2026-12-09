namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A hosted listing in a data export.
/// </summary>
public sealed record DataExportListing(
    Guid Id,
    string Name,
    string City,
    string Country,
    decimal Price,
    string Currency,
    bool IsListed,
    bool Deleted,
    DateTime CreatedOnUtc);
