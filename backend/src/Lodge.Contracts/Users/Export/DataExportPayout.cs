namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A host payout in a data export.
/// </summary>
public sealed record DataExportPayout(
    Guid Id,
    Guid? BookingId,
    Guid? ExperienceBookingId,
    decimal Amount,
    string Currency,
    string Status,
    DateOnly ScheduledFor,
    DateTime? PaidOnUtc,
    DateTime CreatedOnUtc);
