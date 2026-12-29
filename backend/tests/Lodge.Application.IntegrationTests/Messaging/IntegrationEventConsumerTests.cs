using System.Collections.Concurrent;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Notifications;
using Lodge.BackgroundTasks.Tasks;
using Lodge.Infrastructure.Messaging;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;

namespace Lodge.Application.IntegrationTests.Messaging;

/// <summary>
/// Runs the publisher and the consumer against a real RabbitMQ.
/// </summary>
public sealed class IntegrationEventConsumerTests : IAsyncLifetime
{
    private const int MaxAttempts = 3;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly RabbitMqContainer _container = new RabbitMqBuilder("rabbitmq:4-alpine").Build();
    private readonly TestHandler _handler = new();
    private ServiceProvider _services = null!;
    private IHostedService _consumer = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();

        ConnectionFactory endpoint = new() { Uri = new Uri(_container.GetConnectionString()) };

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Options.Create(new MessageBrokerOptions
        {
            HostName = endpoint.HostName,
            Port = endpoint.Port,
            UserName = endpoint.UserName,
            Password = endpoint.Password,
            MaxDeliveryAttempts = MaxAttempts,
            RetryDelaySeconds = 1,
        }));
        services.AddSingleton<RabbitMqConnectionProvider>();
        services.AddSingleton<FailedMessageRouter>();
        services.AddSingleton<IIntegrationEventPublisher, IntegrationEventPublisher>();
        services.AddSingleton<IPublisher>(_handler);
        services.AddSingleton<IntegrationEventConsumerBackgroundService>();

        _services = services.BuildServiceProvider();
        _consumer = _services.GetRequiredService<IntegrationEventConsumerBackgroundService>();
        await _consumer.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _consumer.StopAsync(CancellationToken.None);
        await _services.DisposeAsync();
        await _container.DisposeAsync();
    }

    [Fact]
    public async Task Consumer_Should_Retry_DeadLetter_AndReconnect()
    {
        // Fails twice (once with a timeout, as an HTTP client reports it) and then succeeds.
        Guid flaky = Guid.NewGuid();
        _handler.Failures[flaky] = new([new TaskCanceledException("timeout"), new InvalidOperationException("boom")]);
        await PublishAsync(flaky);
        await WaitUntilAsync(() => _handler.Handled.Contains(flaky));
        _handler.Attempts[flaky].Should().Be(3);

        // Never succeeds: ends up in the dead-letter queue after the last attempt.
        Guid poison = Guid.NewGuid();
        _handler.Failures[poison] = new(Enumerable.Repeat(new InvalidOperationException("boom"), 100));
        await PublishAsync(poison);
        await WaitUntilAsync(async () => await CountDeadLettersAsync() == 1);
        _handler.Attempts[poison].Should().Be(MaxAttempts);

        // Unreadable messages do not block the queue.
        await PublishRawAsync(typeof(BookingExpiredIntegrationEvent).FullName!, "{ not json"u8.ToArray());
        await PublishRawAsync("Some.Unknown.Type", "{}"u8.ToArray());
        await WaitUntilAsync(async () => await CountDeadLettersAsync() == 3);

        // A lost connection is replaced, by the publisher and by the consumer.
        IConnection connection = await _services.GetRequiredService<RabbitMqConnectionProvider>().GetConnectionAsync();
        await connection.CloseAsync();
        Guid afterReconnect = Guid.NewGuid();
        await PublishAsync(afterReconnect);
        await WaitUntilAsync(() => _handler.Handled.Contains(afterReconnect));
    }

    private Task PublishAsync(Guid bookingId) =>
        _services.GetRequiredService<IIntegrationEventPublisher>()
            .PublishAsync(new BookingExpiredIntegrationEvent(bookingId), TestContext.Current.CancellationToken);

    private async Task PublishRawAsync(string type, byte[] body)
    {
        RabbitMqConnectionProvider provider = _services.GetRequiredService<RabbitMqConnectionProvider>();
        await using IChannel channel = await provider.CreatePublishChannelAsync();

        await channel.BasicPublishAsync(
            string.Empty,
            provider.Options.QueueName,
            mandatory: true,
            new BasicProperties { Type = type },
            body);
    }

    private async Task<uint> CountDeadLettersAsync()
    {
        RabbitMqConnectionProvider provider = _services.GetRequiredService<RabbitMqConnectionProvider>();
        await using IChannel channel = await provider.CreateChannelAsync();

        return await channel.MessageCountAsync(provider.Options.DeadLetterQueueName);
    }

    private static Task WaitUntilAsync(Func<bool> condition) => WaitUntilAsync(() => Task.FromResult(condition()));

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        using var timeout = new CancellationTokenSource(Patience);

        while (!await condition())
        {
            await Task.Delay(100, timeout.Token);
        }
    }

    private sealed class TestHandler : IPublisher
    {
        public ConcurrentDictionary<Guid, ConcurrentQueue<Exception>> Failures { get; } = new();

        public ConcurrentDictionary<Guid, int> Attempts { get; } = new();

        public ConcurrentBag<Guid> Handled { get; } = [];

        public Task Publish(object notification, CancellationToken cancellationToken = default)
        {
            Guid id = ((BookingExpiredIntegrationEvent)notification).BookingId;
            Attempts.AddOrUpdate(id, 1, (_, attempts) => attempts + 1);

            if (Failures.TryGetValue(id, out ConcurrentQueue<Exception>? failures) && failures.TryDequeue(out Exception? failure))
            {
                return Task.FromException(failure);
            }

            Handled.Add(id);

            return Task.CompletedTask;
        }

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Publish((object)notification, cancellationToken);
    }
}
