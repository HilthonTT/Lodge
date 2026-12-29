using Lodge.Application.Bookings.Cancel;
using Lodge.Application.Bookings.Reserve;
using Lodge.Application.IntegrationTests.Abstractions;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Messaging;
using Lodge.Persistence.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lodge.Application.IntegrationTests.Outbox;

public class ProcessOutboxMessagesJobTests(IntegrationTestWebFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public async Task Job_Should_RetryAFailedMessage_WithoutLosingItOrRepeatingItsDatabaseChanges()
    {
        Guid bookingId = await CancelledBookingAsync();

        // The cancellation posts a system message to the conversation and publishes to the broker, which is down.
        Factory.Publisher.IsDown = true;

        try
        {
            await ProcessAsync();
        }
        finally
        {
            Factory.Publisher.IsDown = false;
        }

        OutboxRow failed = await GetCancelledMessageAsync(bookingId);
        failed.Attempts.Should().Be(1);
        failed.Processed.Should().BeFalse("a failed message must be tried again");
        failed.Error.Should().Contain("The broker is down.");
        (await CountSystemMessagesAsync(bookingId)).Should().Be(0, "a failed attempt is rolled back");

        // It is not due before its delay has passed.
        await ProcessAsync();
        (await GetCancelledMessageAsync(bookingId)).Processed.Should().BeFalse();

        await DbContext.Database.ExecuteSqlAsync(
            $"UPDATE outbox_messages SET next_attempt_on_utc = now() - interval '1 second' WHERE processed_on_utc IS NULL");
        await ProcessAsync();

        OutboxRow retried = await GetCancelledMessageAsync(bookingId);
        retried.Processed.Should().BeTrue();
        retried.Error.Should().BeNull();
        (await CountSystemMessagesAsync(bookingId)).Should().Be(1);
        Factory.Publisher.Published.OfType<BookingCancelledIntegrationEvent>()
            .Should().ContainSingle(e => e.BookingId == bookingId);
    }

    [Fact]
    public async Task Job_Should_GiveUp_AfterTheLastAttempt()
    {
        Guid bookingId = await CancelledBookingAsync();
        await DbContext.Database.ExecuteSqlAsync(
            $"UPDATE outbox_messages SET attempts = 14 WHERE processed_on_utc IS NULL AND content::text LIKE '%' || {bookingId.ToString()} || '%'");

        Factory.Publisher.IsDown = true;

        try
        {
            await ProcessAsync();
        }
        finally
        {
            Factory.Publisher.IsDown = false;
        }

        OutboxRow message = await GetCancelledMessageAsync(bookingId);
        message.Attempts.Should().Be(15);
        message.Processed.Should().BeTrue();
        message.Error.Should().NotBeNull();
    }

    private async Task<Guid> CancelledBookingAsync()
    {
        Guid userId = await CreateAndSignInUserAsync();
        Guid apartmentId = await DbContext.Apartments
            .Where(a => a.InstantBook && a.MinNights <= 2)
            .OrderBy(a => a.Id)
            .Select(a => a.Id)
            .FirstAsync();
        DateOnly start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(Random.Shared.Next(20_000, 900_000));

        Result<Guid> booking = await Sender.Send(
            new ReserveBookingCommand(Guid.NewGuid(), apartmentId, userId, start, start.AddDays(2), GuestCount: 1));
        booking.IsSuccess.Should().BeTrue();

        // Dispatch everything else first, so only the cancellation is waiting.
        await ProcessAsync();

        (await Sender.Send(new CancelBookingCommand(userId, booking.Value))).IsSuccess.Should().BeTrue();

        return booking.Value;
    }

    private async Task ProcessAsync()
    {
        await using AsyncServiceScope scope = Factory.Services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<IProcessOutboxMessagesJob>().ProcessAsync();
    }

    private Task<OutboxRow> GetCancelledMessageAsync(Guid bookingId) =>
        DbContext.Database
            .SqlQuery<OutboxRow>(
                $"""
                SELECT attempts, processed_on_utc IS NOT NULL AS processed, error
                FROM outbox_messages
                WHERE name LIKE '%BookingCancelledDomainEvent' AND content::text LIKE '%' || {bookingId.ToString()} || '%'
                """)
            .SingleAsync();

    private Task<int> CountSystemMessagesAsync(Guid bookingId) =>
        DbContext.Messages.AsNoTracking().CountAsync(message =>
            message.BookingId == bookingId && message.SystemEvent == SystemEvents.BookingCancelledByGuest);

    private sealed record OutboxRow(int Attempts, bool Processed, string? Error);
}
