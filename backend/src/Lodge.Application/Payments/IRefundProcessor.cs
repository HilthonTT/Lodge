using Lodge.Domain.Bookings;

namespace Lodge.Application.Payments;

/// <summary>
/// Sends the pending refund of a cancelled booking (called by the integration event consumer).
/// </summary>
public interface IRefundProcessor
{
    /// <summary>
    /// Refunds the booking through Stripe (idempotency key = booking id) or simulates it, and records the outcome
    /// (<see cref="RefundStatus.Succeeded"/> or <see cref="RefundStatus.Failed"/>). Does nothing unless the refund
    /// is <see cref="RefundStatus.Pending"/>. Throws on transient provider errors: the refund stays pending and the
    /// message is delivered again.
    /// </summary>
    Task ProcessAsync(Guid bookingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Refunds a cancelled experience booking the same way (idempotency key = experience booking id).
    /// </summary>
    Task ProcessExperienceAsync(Guid experienceBookingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Refunds a payment that did not pay for anything (idempotency key = payment id). Throws when that fails, so the
    /// message ends up in the dead-letter queue: no booking records this refund.
    /// </summary>
    Task ProcessUnappliedPaymentAsync(
        string paymentIntentId,
        decimal amount,
        string currency,
        CancellationToken cancellationToken = default);
}
