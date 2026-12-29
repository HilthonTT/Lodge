using Lodge.Domain.Core.Events;

namespace Lodge.Domain.Bookings.Events;

/// <summary>
/// Raised when a payment arrived that does not pay for anything (the booking was already paid, or its price changed
/// after the checkout started), so it has to be sent back in full.
/// </summary>
/// <param name="BookingId">The booking or experience booking the payment was meant for.</param>
/// <param name="PaymentIntentId">The payment to refund.</param>
/// <param name="Amount">The amount paid.</param>
/// <param name="Currency">The currency of the payment.</param>
public sealed record UnappliedPaymentReceivedDomainEvent(
    Guid BookingId,
    string PaymentIntentId,
    decimal Amount,
    string Currency) : IDomainEvent;
