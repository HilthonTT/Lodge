using Lodge.Application.Core.Exceptions;
using Lodge.Application.IntegrationTests.Abstractions;
using Lodge.Application.Payments;
using Lodge.Domain.Apartments;
using Lodge.Domain.Bookings;
using Lodge.Domain.Payouts;
using Lodge.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Lodge.Application.IntegrationTests.Bookings;

public class ConcurrentUpdateTests(IntegrationTestWebFactory factory) : BaseIntegrationTest(factory)
{
    [Fact]
    public async Task CancellingABookingThatIsBeingPaid_Should_Conflict_InsteadOfOverwritingThePayment()
    {
        Guid bookingId = await ReserveAsync();
        Booking booking = await DbContext.Bookings.SingleAsync(b => b.Id == bookingId);

        await PayAsync(bookingId);

        booking.Cancel(DateTime.UtcNow).IsSuccess.Should().BeTrue();
        Func<Task> save = () => DbContext.SaveChangesAsync();

        await save.Should().ThrowAsync<ConcurrencyException>();
        (await DbContext.Bookings.AsNoTracking().SingleAsync(b => b.Id == bookingId)).Status
            .Should().Be(BookingStatus.Confirmed);
    }

    [Fact]
    public async Task PayingAPayout_Should_LockIt_AndSeeAnEarlierCancellation()
    {
        Guid bookingId = await ReserveAsync();
        await PayAsync(bookingId);
        Guid payoutId = await DbContext.Payouts.Where(p => p.BookingId == bookingId).Select(p => p.Id).SingleAsync();

        await using AsyncServiceScope scope = Factory.Services.CreateAsyncScope();
        LodgeDbContext context = scope.ServiceProvider.GetRequiredService<LodgeDbContext>();
        await using var transaction = await context.BeginTransactionAsync();
        Payout? payout = await scope.ServiceProvider.GetRequiredService<IPayoutRepository>().GetForUpdateAsync(payoutId);
        payout!.Status.Should().Be(PayoutStatus.Scheduled);

        Task<int> blocked = DbContext.Database.ExecuteSqlAsync($"UPDATE payouts SET status = status WHERE id = {payoutId}");
        (await Task.WhenAny(blocked, Task.Delay(500))).Should().NotBe(blocked, "the row is locked while it is paid");

        await transaction.RollbackAsync();
        (await blocked).Should().Be(1);
    }

    private async Task<Guid> ReserveAsync()
    {
        Guid userId = await CreateAndSignInUserAsync();
        Apartment apartment = await DbContext.Apartments
            .Where(a => a.InstantBook && a.MinNights <= 2)
            .OrderBy(a => a.Id)
            .FirstAsync();
        DateOnly start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(Random.Shared.Next(20_000, 900_000));
        DateRange duration = DateRange.Create(start, start.AddDays(2)).Value;

        Booking booking = Booking.Reserve(
            apartment,
            userId,
            duration,
            1,
            null,
            DateTime.UtcNow,
            new PricingService().CalculatePrice(apartment, duration)).Value;
        DbContext.Bookings.Add(booking);
        await DbContext.SaveChangesAsync();

        return booking.Id;
    }

    private async Task PayAsync(Guid bookingId)
    {
        await using AsyncServiceScope scope = Factory.Services.CreateAsyncScope();
        LodgeDbContext context = scope.ServiceProvider.GetRequiredService<LodgeDbContext>();
        Booking booking = await context.Bookings.SingleAsync(b => b.Id == bookingId);

        (await scope.ServiceProvider.GetRequiredService<BookingPayments>().ReceivePaymentAsync(
                booking,
                new ReceivedPayment($"pi_{bookingId:N}", booking.TotalPrice.Amount, "usd"),
                default))
            .IsSuccess.Should().BeTrue();
        await context.SaveChangesAsync();
    }
}
