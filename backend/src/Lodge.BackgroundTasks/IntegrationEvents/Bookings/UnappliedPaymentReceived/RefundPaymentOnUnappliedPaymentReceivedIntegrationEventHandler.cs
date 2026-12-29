using Lodge.Application.Payments;
using Lodge.BackgroundTasks.Abstractions.Messaging;

namespace Lodge.BackgroundTasks.IntegrationEvents.Bookings.UnappliedPaymentReceived;

internal sealed class RefundPaymentOnUnappliedPaymentReceivedIntegrationEventHandler(IRefundProcessor refundProcessor)
    : IIntegrationEventHandler<UnappliedPaymentReceivedIntegrationEvent>
{
    public Task Handle(UnappliedPaymentReceivedIntegrationEvent notification, CancellationToken cancellationToken) =>
        refundProcessor.ProcessUnappliedPaymentAsync(
            notification.PaymentIntentId,
            notification.Amount,
            notification.Currency,
            cancellationToken);
}
