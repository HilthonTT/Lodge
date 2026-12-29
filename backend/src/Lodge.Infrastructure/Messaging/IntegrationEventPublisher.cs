using Lodge.Application.Abstractions.Messaging;
using RabbitMQ.Client;

namespace Lodge.Infrastructure.Messaging;

/// <summary>
/// Publishes integration events as persistent messages to the integration event queue. Completes once the broker has
/// confirmed the message, and throws otherwise, so the outbox knows whether to try again.
/// </summary>
internal sealed class IntegrationEventPublisher(RabbitMqConnectionProvider connectionProvider) : IIntegrationEventPublisher
{
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(15);

    public async Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(PublishTimeout);

        await using IChannel channel = await connectionProvider.CreatePublishChannelAsync(timeout.Token);

        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            Type = IntegrationEventSerializer.GetTypeName(integrationEvent),
            MessageId = Guid.NewGuid().ToString(),
        };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: connectionProvider.Options.QueueName,
            mandatory: true,
            basicProperties: properties,
            body: IntegrationEventSerializer.Serialize(integrationEvent),
            cancellationToken: timeout.Token);
    }
}
