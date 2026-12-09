namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A wishlist in a data export.
/// </summary>
public sealed record DataExportWishlist(Guid Id, string Name, DateTime CreatedOnUtc, List<DataExportWishlistItem> Items);
