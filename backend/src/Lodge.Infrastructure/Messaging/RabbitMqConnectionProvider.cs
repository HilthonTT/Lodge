using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Lodge.Infrastructure.Messaging;

/// <summary>
/// Owns the single, lazily created RabbitMQ connection of the process (connections are expensive,
/// channels are cheap). Connecting lazily keeps the API bootable while the broker is still starting.
/// </summary>
/// <remarks>
/// A lost connection is replaced by the next caller. The client's automatic recovery is off, because it would compete
/// with that; long-lived users (the consumer) watch their channel and open a new one when it shuts down.
/// </remarks>
public sealed class RabbitMqConnectionProvider(IOptions<MessageBrokerOptions> options) : IAsyncDisposable
{
    private static readonly CreateChannelOptions PublishChannelOptions = new(
        publisherConfirmationsEnabled: true,
        publisherConfirmationTrackingEnabled: true);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _connection;

    public MessageBrokerOptions Options => options.Value;

    public async Task<IConnection> GetConnectionAsync(CancellationToken cancellationToken = default)
    {
        if (_connection is { IsOpen: true } openConnection)
        {
            return openConnection;
        }

        await _lock.WaitAsync(cancellationToken);

        try
        {
            if (_connection is { IsOpen: true })
            {
                return _connection;
            }

            if (_connection is not null)
            {
                await _connection.DisposeAsync();
                _connection = null;
            }

            MessageBrokerOptions brokerOptions = options.Value;

            var factory = new ConnectionFactory
            {
                HostName = brokerOptions.HostName,
                Port = brokerOptions.Port,
                UserName = brokerOptions.UserName,
                Password = brokerOptions.Password,
                VirtualHost = brokerOptions.VirtualHost,
                ClientProvidedName = "lodge-api",
                AutomaticRecoveryEnabled = false,
            };

            _connection = await factory.CreateConnectionAsync(cancellationToken);

            return _connection;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Opens a channel for consuming and makes sure the queues exist.
    /// </summary>
    public Task<IChannel> CreateChannelAsync(CancellationToken cancellationToken = default) =>
        CreateChannelAsync(null, cancellationToken);

    /// <summary>
    /// Opens a channel on which publishing completes only once the broker has taken responsibility for the message,
    /// and throws when it has not.
    /// </summary>
    public Task<IChannel> CreatePublishChannelAsync(CancellationToken cancellationToken = default) =>
        CreateChannelAsync(PublishChannelOptions, cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        _lock.Dispose();
    }

    private async Task<IChannel> CreateChannelAsync(
        CreateChannelOptions? channelOptions,
        CancellationToken cancellationToken)
    {
        IConnection connection = await GetConnectionAsync(cancellationToken);

        IChannel channel = await connection.CreateChannelAsync(channelOptions, cancellationToken);

        try
        {
            await DeclareQueuesAsync(channel, cancellationToken);

            return channel;
        }
        catch
        {
            await channel.DisposeAsync();
            throw;
        }
    }

    private async Task DeclareQueuesAsync(IChannel channel, CancellationToken cancellationToken)
    {
        MessageBrokerOptions brokerOptions = options.Value;

        await DeclareAsync(brokerOptions.QueueName);
        await DeclareAsync(brokerOptions.DeadLetterQueueName);

        // Nothing consumes this queue: messages wait here until they expire, and RabbitMQ then moves them back.
        await DeclareAsync(brokerOptions.RetryQueueName, new Dictionary<string, object?>
        {
            ["x-dead-letter-exchange"] = string.Empty,
            ["x-dead-letter-routing-key"] = brokerOptions.QueueName,
        });

        Task DeclareAsync(string queue, Dictionary<string, object?>? arguments = null) => channel.QueueDeclareAsync(
            queue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: arguments,
            cancellationToken: cancellationToken);
    }
}
