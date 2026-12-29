using Lodge.Application.Abstractions.Messaging;
using Lodge.Domain.Payouts.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Lodge.Application.Payouts;

/// <summary>
/// Retries the payouts on hold once the host's payout account becomes active. Runs in its own scope, because the job
/// commits after every transfer and must not take part in the outbox processor's transaction.
/// </summary>
internal sealed class PayHeldPayoutsOnPayoutAccountActivatedDomainEventHandler(IServiceScopeFactory serviceScopeFactory)
    : IDomainEventHandler<PayoutAccountActivatedDomainEvent>
{
    public async Task Handle(PayoutAccountActivatedDomainEvent notification, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = serviceScopeFactory.CreateAsyncScope();

        await scope.ServiceProvider
            .GetRequiredService<IPayDuePayoutsJob>()
            .PayDueForHostAsync(notification.UserId, cancellationToken);
    }
}
