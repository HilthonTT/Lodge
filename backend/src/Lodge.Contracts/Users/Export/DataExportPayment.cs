namespace Lodge.Contracts.Users.Export;

/// <summary>
/// A payment (and its refund, if any) in a data export.
/// </summary>
/// <param name="Kind"><c>stay</c> or <c>experience</c>.</param>
/// <param name="BookingId">The stay or experience booking.</param>
/// <param name="Amount">The amount paid.</param>
/// <param name="Currency">The currency.</param>
/// <param name="PaidOnUtc">When it was paid.</param>
/// <param name="PaymentReference">The payment provider's reference.</param>
/// <param name="RefundAmount">The refunded amount, or null.</param>
/// <param name="RefundStatus">The refund status name (<c>None</c>, <c>Pending</c>, <c>Succeeded</c>, ...).</param>
/// <param name="RefundedOnUtc">When the refund succeeded, or null.</param>
public sealed record DataExportPayment(
    string Kind,
    Guid BookingId,
    decimal Amount,
    string Currency,
    DateTime? PaidOnUtc,
    string? PaymentReference,
    decimal? RefundAmount,
    string RefundStatus,
    DateTime? RefundedOnUtc);
