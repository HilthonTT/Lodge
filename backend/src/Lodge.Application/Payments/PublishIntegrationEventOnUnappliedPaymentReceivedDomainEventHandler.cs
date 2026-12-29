using Lodge.Application.Abstractions.Messaging;
using Lodge.Domain.Bookings.Events;

namespace Lodge.Application.Payments;

internal sealed class PublishIntegrationEventOnUnappliedPaymentReceivedDomainEventHandler(
    IIntegrationEventPublisher integrationEventPublisher) : IDomainEventHandler<UnappliedPaymentReceivedDomainEvent>
{
    public Task Handle(UnappliedPaymentReceivedDomainEvent notification, CancellationToken cancellationToken) =>
        integrationEventPublisher.PublishAsync(
            new UnappliedPaymentReceivedIntegrationEvent(
                notification.BookingId,
                notification.PaymentIntentId,
                notification.Amount,
                notification.Currency),
            cancellationToken);
}
