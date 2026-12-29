using Lodge.Application.Abstractions.Messaging;

namespace Lodge.Application.Payments;

/// <summary>
/// Published to the message broker when a payment that does not pay for anything has to be refunded.
/// </summary>
public sealed record UnappliedPaymentReceivedIntegrationEvent(
    Guid BookingId,
    string PaymentIntentId,
    decimal Amount,
    string Currency) : IIntegrationEvent;
