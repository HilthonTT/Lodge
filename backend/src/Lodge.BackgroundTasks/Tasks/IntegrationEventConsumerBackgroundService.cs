using System.Text.Json;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Infrastructure.Messaging;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Lodge.BackgroundTasks.Tasks;

/// <summary>
/// Consumes integration events from RabbitMQ and dispatches them to the MediatR integration event handlers.
/// </summary>
/// <remarks>
/// Messages are acknowledged only after all handlers succeeded. A failing message is retried later and finally moved to
/// the dead-letter queue (see <see cref="FailedMessageRouter"/>), so it neither blocks the queue nor gets lost. Handlers
/// can therefore see an event more than once. When the connection is lost, the consumer reconnects.
/// </remarks>
internal sealed partial class IntegrationEventConsumerBackgroundService(
    RabbitMqConnectionProvider connectionProvider,
    FailedMessageRouter failedMessageRouter,
    IServiceScopeFactory serviceScopeFactory,
    ILogger<IntegrationEventConsumerBackgroundService> logger) : BackgroundService
{
    private const ushort PrefetchCount = 10;
    private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeUntilDisconnectedAsync(stoppingToken);

                LogDisconnected(logger, ReconnectDelay.TotalSeconds);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The consumer must outlive any broker problem.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                LogBrokerUnavailable(logger, exception, ReconnectDelay.TotalSeconds);
            }

            await Task.Delay(ReconnectDelay, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ConsumeUntilDisconnectedAsync(CancellationToken stoppingToken)
    {
        await using IChannel channel = await connectionProvider.CreateChannelAsync(stoppingToken);

        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        channel.ChannelShutdownAsync += (_, _) =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };

        await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: PrefetchCount, global: false, stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += (_, eventArgs) => OnMessageReceivedAsync(channel, eventArgs, stoppingToken);

        // The broker cancels the consumer when the queue is deleted, without closing the channel.
        consumer.UnregisteredAsync += (_, _) =>
        {
            disconnected.TrySetResult();
            return Task.CompletedTask;
        };

        await channel.BasicConsumeAsync(
            connectionProvider.Options.QueueName,
            autoAck: false,
            consumer,
            stoppingToken);

        LogConsuming(logger, connectionProvider.Options.QueueName);

        await disconnected.Task.WaitAsync(stoppingToken);
    }

    private async Task OnMessageReceivedAsync(
        IChannel channel,
        BasicDeliverEventArgs eventArgs,
        CancellationToken cancellationToken)
    {
        string? type = eventArgs.BasicProperties.Type;

        try
        {
            IIntegrationEvent? integrationEvent = Deserialize(eventArgs);

            if (integrationEvent is null)
            {
                await failedMessageRouter.RouteAsync(eventArgs, canRetry: false, cancellationToken);
                LogUnreadableMessage(logger, type);
            }
            else
            {
                await HandleAsync(integrationEvent, eventArgs, cancellationToken);
            }

            await channel.BasicAckAsync(eventArgs.DeliveryTag, multiple: false, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down: the broker delivers the unacknowledged message again.
        }
#pragma warning disable CA1031 // Not acknowledged and not routed: hand the message back to the broker.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogRoutingFailed(logger, exception, type);

            if (channel.IsOpen)
            {
                await channel.BasicNackAsync(eventArgs.DeliveryTag, multiple: false, requeue: true, cancellationToken);
            }
        }
    }

    private async Task HandleAsync(
        IIntegrationEvent integrationEvent,
        BasicDeliverEventArgs eventArgs,
        CancellationToken cancellationToken)
    {
        try
        {
            await using AsyncServiceScope scope = serviceScopeFactory.CreateAsyncScope();

            await scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(integrationEvent, cancellationToken);
        }
        // Timeouts of HTTP or SMTP calls are also OperationCanceledExceptions; only a shutdown is not a failure.
#pragma warning disable CA1031 // Any handler failure is retried and finally dead-lettered.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            string eventType = integrationEvent.GetType().Name;

            if (await failedMessageRouter.RouteAsync(eventArgs, canRetry: true, cancellationToken))
            {
                LogRetrying(logger, exception, eventType, connectionProvider.Options.RetryDelaySeconds);
            }
            else
            {
                LogDeadLettered(logger, exception, eventType, connectionProvider.Options.DeadLetterQueueName);
            }
        }
    }

    /// <summary>
    /// Reads the event, or returns null when its type is unknown or its body is not valid JSON.
    /// </summary>
    private static IIntegrationEvent? Deserialize(BasicDeliverEventArgs eventArgs)
    {
        try
        {
            return IntegrationEventSerializer.Deserialize(eventArgs.BasicProperties.Type, eventArgs.Body.Span);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Message broker unavailable, retrying in {DelaySeconds}s")]
    private static partial void LogBrokerUnavailable(ILogger logger, Exception exception, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lost the connection to the message broker, reconnecting in {DelaySeconds}s")]
    private static partial void LogDisconnected(ILogger logger, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "Consuming integration events from queue {QueueName}")]
    private static partial void LogConsuming(ILogger logger, string queueName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Dead-lettered an unreadable message of type {Type}")]
    private static partial void LogUnreadableMessage(ILogger logger, string? type);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to handle {EventType}; retrying in {DelaySeconds}s")]
    private static partial void LogRetrying(ILogger logger, Exception exception, string eventType, int delaySeconds);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Failed to handle {EventType} too often; moved it to {QueueName}")]
    private static partial void LogDeadLettered(ILogger logger, Exception exception, string eventType, string queueName);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not acknowledge or re-route a message of type {Type}")]
    private static partial void LogRoutingFailed(ILogger logger, Exception exception, string? type);
}
