using System.Collections.Concurrent;
using Lodge.Application.Abstractions.Messaging;

namespace Lodge.Application.IntegrationTests.Abstractions;

/// <summary>
/// Records integration events instead of sending them to RabbitMQ, and can act like a broker that is down.
/// </summary>
public sealed class TestIntegrationEventPublisher : IIntegrationEventPublisher
{
    public ConcurrentQueue<IIntegrationEvent> Published { get; } = new();

    public bool IsDown { get; set; }

    public Task PublishAsync(IIntegrationEvent integrationEvent, CancellationToken cancellationToken = default)
    {
        if (IsDown)
        {
            throw new InvalidOperationException("The broker is down.");
        }

        Published.Enqueue(integrationEvent);

        return Task.CompletedTask;
    }
}
