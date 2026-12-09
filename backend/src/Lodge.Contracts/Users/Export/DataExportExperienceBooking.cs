namespace Lodge.Contracts.Users.Export;

/// <summary>
/// An experience booked as a guest in a data export.
/// </summary>
public sealed record DataExportExperienceBooking(
    Guid Id,
    Guid ExperienceId,
    string ExperienceTitle,
    DateTime SessionStartsAtUtc,
    int GuestCount,
    string Status,
    decimal TotalPrice,
    string Currency,
    DateTime CreatedOnUtc,
    DateTime? CancelledOnUtc,
    DateTime? CompletedOnUtc);
