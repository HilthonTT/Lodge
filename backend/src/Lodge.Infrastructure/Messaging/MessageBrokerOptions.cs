using System.ComponentModel.DataAnnotations;

namespace Lodge.Infrastructure.Messaging;

/// <summary>
/// RabbitMQ settings (section <c>MessageBroker</c>).
/// </summary>
public sealed class MessageBrokerOptions
{
    public const string SectionName = "MessageBroker";

    [Required]
    public string HostName { get; set; } = "localhost";

    [Range(1, 65535)]
    public int Port { get; set; } = 5672;

    [Required]
    public string UserName { get; set; } = "guest";

    [Required]
    public string Password { get; set; } = "guest";

    public string VirtualHost { get; set; } = "/";

    [Required]
    public string QueueName { get; set; } = "lodge-queue";

    /// <summary>
    /// How often a message is handled before it is moved to <see cref="DeadLetterQueueName"/>.
    /// </summary>
    [Range(1, 100)]
    public int MaxDeliveryAttempts { get; set; } = 10;

    /// <summary>
    /// The time a failed message waits in <see cref="RetryQueueName"/> before it is handled again.
    /// </summary>
    [Range(1, 86400)]
    public int RetryDelaySeconds { get; set; } = 60;

    public string RetryQueueName => $"{QueueName}.retry";

    public string DeadLetterQueueName => $"{QueueName}.dead-letter";
}
