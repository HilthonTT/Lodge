using Lodge.Domain.Bookings;
using Lodge.Domain.Bookings.Events;

namespace Lodge.Domain.UnitTests.Bookings;

public class ReturnPaymentTests
{
    private static readonly DateTime UtcNow = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void PaymentOfACancelledBooking_Should_BeRecorded_AndRefundedInFull()
    {
        Booking booking = Reserve();
        booking.Cancel(UtcNow);
        booking.ClearDomainEvents();

        booking.ReturnPayment("pi_late", 200, "usd", UtcNow);

        booking.Status.Should().Be(BookingStatus.Cancelled);
        booking.PaymentIntentId.Should().Be("pi_late");
        booking.AmountPaid.Should().Be(200);
        booking.RefundAmount.Should().Be(200);
        booking.RefundStatus.Should().Be(RefundStatus.Pending);
        booking.DomainEvents.Should().ContainSingle().Which.Should().Be(new BookingRefundRequestedDomainEvent(booking.Id));
    }

    [Fact]
    public void PaymentOfAnExpiredReservation_Should_BeRefundedInFull()
    {
        Booking booking = Reserve();
        booking.ExpireUnpaid(UtcNow).IsSuccess.Should().BeTrue();
        booking.ClearDomainEvents();

        booking.ReturnPayment("pi_late", 200, "usd", UtcNow);

        booking.Status.Should().Be(BookingStatus.Expired);
        booking.RefundAmount.Should().Be(200);
        booking.RefundStatus.Should().Be(RefundStatus.Pending);
    }

    [Fact]
    public void PaidBooking_Should_NotExpire()
    {
        Booking booking = Reserve();
        booking.ConfirmPayment("pi_first", 200, UtcNow);

        booking.ExpireUnpaid(UtcNow).Error.Should().Be(BookingErrors.NotReserved);
        booking.Status.Should().Be(BookingStatus.Confirmed);
    }

    [Fact]
    public void SecondPayment_Should_BeReturned_WithoutTouchingTheFirst()
    {
        Booking booking = Reserve();
        booking.ConfirmPayment("pi_first", 200, UtcNow);
        booking.ClearDomainEvents();

        booking.ReturnPayment("pi_second", 200, "usd", UtcNow);

        booking.Status.Should().Be(BookingStatus.Confirmed);
        booking.PaymentIntentId.Should().Be("pi_first");
        booking.RefundStatus.Should().Be(RefundStatus.None);
        booking.DomainEvents.Should().ContainSingle().Which.Should()
            .Be(new UnappliedPaymentReceivedDomainEvent(booking.Id, "pi_second", 200, "usd"));
    }

    [Fact]
    public void PaymentOfAnOutdatedPrice_Should_BeReturned_AndLeaveTheBookingPayable()
    {
        Booking booking = Reserve();
        booking.ClearDomainEvents();

        booking.ReturnPayment("pi_old_price", 150, "usd", UtcNow);

        booking.PaymentIntentId.Should().BeNull();
        booking.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<UnappliedPaymentReceivedDomainEvent>();
        booking.ConfirmPayment("pi_new_price", 200, UtcNow).IsSuccess.Should().BeTrue();
    }

    private static Booking Reserve() =>
        TestData.Reserve(TestData.CreateApartment(100, 0), new DateOnly(2026, 6, 8), 2, UtcNow);
}
