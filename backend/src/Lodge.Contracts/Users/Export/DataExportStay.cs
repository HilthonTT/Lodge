namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A stay booked as a guest in a data export. <see cref="Status"/> is the status name, e.g. <c>Confirmed</c>.
/// </summary>
public sealed record DataExportStay(
    Guid Id,
    Guid ApartmentId,
    string ListingName,
    DateOnly StartDate,
    DateOnly EndDate,
    int GuestCount,
    string Status,
    decimal TotalPrice,
    string Currency,
    string CancellationPolicy,
    string? MessageToHost,
    DateTime CreatedOnUtc,
    DateTime? CancelledOnUtc,
    DateTime? CompletedOnUtc);
