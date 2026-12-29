using System.Globalization;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Lodge.Infrastructure.Messaging;

/// <summary>
/// Decides what happens to a message whose handling failed: it is delivered again after
/// <see cref="MessageBrokerOptions.RetryDelaySeconds"/>, and kept in the dead-letter queue once it has failed
/// <see cref="MessageBrokerOptions.MaxDeliveryAttempts"/> times.
/// </summary>
public sealed class FailedMessageRouter(RabbitMqConnectionProvider connectionProvider)
{
    /// <summary>
    /// The number of failed deliveries of the message.
    /// </summary>
    public const string AttemptsHeader = "x-lodge-attempts";

    /// <summary>
    /// Copies the message to the retry or the dead-letter queue. The caller acknowledges the original afterwards; a
    /// crash in between can only duplicate the message, not lose it.
    /// </summary>
    /// <param name="message">The failed message.</param>
    /// <param name="canRetry">False for messages that can never succeed, e.g. of an unknown type.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the message will be retried, false when it was dead-lettered.</returns>
    public async Task<bool> RouteAsync(BasicDeliverEventArgs message, bool canRetry, CancellationToken cancellationToken)
    {
        MessageBrokerOptions options = connectionProvider.Options;

        int attempts = GetAttempts(message.BasicProperties) + 1;
        bool retry = canRetry && attempts < options.MaxDeliveryAttempts;

        var properties = new BasicProperties(message.BasicProperties)
        {
            Persistent = true,
            Headers = new Dictionary<string, object?> { [AttemptsHeader] = attempts },
        };

        if (retry)
        {
            properties.Expiration = TimeSpan.FromSeconds(options.RetryDelaySeconds)
                .TotalMilliseconds
                .ToString("F0", CultureInfo.InvariantCulture);
        }
        else
        {
            properties.ClearExpiration();
        }

        await using IChannel channel = await connectionProvider.CreatePublishChannelAsync(cancellationToken);

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: retry ? options.RetryQueueName : options.DeadLetterQueueName,
            mandatory: true,
            basicProperties: properties,
            body: message.Body,
            cancellationToken: cancellationToken);

        return retry;
    }

    private static int GetAttempts(IReadOnlyBasicProperties properties) =>
        properties.Headers?.TryGetValue(AttemptsHeader, out object? value) == true && value is int attempts
            ? attempts
            : 0;
}
