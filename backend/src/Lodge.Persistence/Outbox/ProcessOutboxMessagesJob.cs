using System.Data.Common;
using Dapper;
using Lodge.Application.Abstractions.Realtime;
using Lodge.Domain.Core.Events;
using Lodge.Domain.Core.Primitives;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Npgsql;

namespace Lodge.Persistence.Outbox;

/// <summary>
/// Dispatches the domain events stored in the outbox.
/// </summary>
/// <remarks>
/// <para>
/// Every message gets its own scope and transaction, which covers both the handlers' database changes and marking the
/// message as processed. A failing message therefore leaves nothing half done and does not affect the others. Rows are
/// locked with <c>FOR UPDATE SKIP LOCKED</c>, so several API instances can run the job concurrently.
/// </para>
/// <para>
/// Failed messages are retried with an increasing delay (see <see cref="OutboxOptions.MaxAttempts"/>). Effects outside
/// the database, such as publishing to RabbitMQ, are at-least-once.
/// </para>
/// </remarks>
internal sealed partial class ProcessOutboxMessagesJob(
    IServiceScopeFactory serviceScopeFactory,
    NpgsqlDataSource dataSource,
    IDateTimeProvider dateTimeProvider,
    IOptions<OutboxOptions> options,
    ILogger<ProcessOutboxMessagesJob> logger) : IProcessOutboxMessagesJob
{
    public async Task ProcessAsync()
    {
        int processed = 0;

        // A failed message is not due again within this run, so the loop never sees the same message twice.
        while (processed < options.Value.BatchSize && await ProcessNextAsync())
        {
            processed++;
        }

        if (processed > 0)
        {
            LogProcessed(logger, processed);
        }
    }

    /// <summary>
    /// Dispatches the oldest due message.
    /// </summary>
    /// <returns>False when no message is due.</returns>
    private async Task<bool> ProcessNextAsync()
    {
        await using AsyncServiceScope scope = serviceScopeFactory.CreateAsyncScope();

        LodgeDbContext context = scope.ServiceProvider.GetRequiredService<LodgeDbContext>();

        await using IDbContextTransaction transaction = await context.BeginTransactionAsync();

        DbConnection connection = context.Database.GetDbConnection();
        DbTransaction dbTransaction = transaction.GetDbTransaction();

        OutboxMessageResponse? message = await connection.QueryFirstOrDefaultAsync<OutboxMessageResponse>(
            """
            SELECT id, content, attempts
            FROM outbox_messages
            WHERE processed_on_utc IS NULL
              AND (next_attempt_on_utc IS NULL OR next_attempt_on_utc <= @UtcNow)
            ORDER BY created_on_utc
            LIMIT 1
            FOR UPDATE SKIP LOCKED
            """,
            new { dateTimeProvider.UtcNow },
            dbTransaction);

        if (message is null)
        {
            return false;
        }

        try
        {
            IDomainEvent domainEvent =
                JsonConvert.DeserializeObject<IDomainEvent>(message.Content, OutboxSerializer.Settings)
                ?? throw new JsonSerializationException("The outbox message has no content.");

            await scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(domainEvent);

            await connection.ExecuteAsync(
                "UPDATE outbox_messages SET processed_on_utc = @UtcNow, error = NULL WHERE id = @Id",
                new { message.Id, dateTimeProvider.UtcNow },
                dbTransaction);

            await transaction.CommitAsync();
        }
#pragma warning disable CA1031 // A failing message must not stop the batch; the error is stored on the row.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            await transaction.RollbackAsync();
            await RecordFailureAsync(message, exception);

            return true;
        }

        // Only now can clients read what the handlers wrote.
        await scope.ServiceProvider.GetRequiredService<IRealtimeOutbox>().FlushAsync();

        return true;
    }

    private async Task RecordFailureAsync(OutboxMessageResponse message, Exception exception)
    {
        int attempts = message.Attempts + 1;
        bool givenUp = attempts >= options.Value.MaxAttempts;
        DateTime utcNow = dateTimeProvider.UtcNow;

        if (givenUp)
        {
            LogGivenUp(logger, exception, message.Id, attempts);
        }
        else
        {
            LogProcessingFailed(logger, exception, message.Id, attempts);
        }

        await using NpgsqlConnection connection = await dataSource.OpenConnectionAsync();

        // Another instance may have dispatched the message after the rollback released its lock.
        await connection.ExecuteAsync(
            """
            UPDATE outbox_messages
            SET attempts = @Attempts,
                next_attempt_on_utc = @NextAttemptOnUtc,
                processed_on_utc = @ProcessedOnUtc,
                error = @Error
            WHERE id = @Id AND processed_on_utc IS NULL
            """,
            new
            {
                message.Id,
                Attempts = attempts,
                NextAttemptOnUtc = givenUp ? (DateTime?)null : utcNow + OutboxOptions.RetryDelay(attempts),
                ProcessedOnUtc = givenUp ? utcNow : (DateTime?)null,
                Error = exception.ToString(),
            });
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} failed (attempt {Attempt}); it will be retried")]
    private static partial void LogProcessingFailed(ILogger logger, Exception exception, Guid messageId, int attempt);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Giving up on outbox message {MessageId} after {Attempts} attempts")]
    private static partial void LogGivenUp(ILogger logger, Exception exception, Guid messageId, int attempts);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processed {Count} outbox messages")]
    private static partial void LogProcessed(ILogger logger, int count);
}
