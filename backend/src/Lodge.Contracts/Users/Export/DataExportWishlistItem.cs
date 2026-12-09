namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A saved listing in a data export.
/// </summary>
public sealed record DataExportWishlistItem(Guid ApartmentId, string ListingName, DateTime AddedOnUtc);
