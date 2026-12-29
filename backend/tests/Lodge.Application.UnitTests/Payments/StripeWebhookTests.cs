using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Experiences;
using Lodge.Application.Payments;
using Lodge.Application.Stripe;
using Lodge.Application.Stripe.Webhook;
using Lodge.Domain.Apartments;
using Lodge.Domain.Bookings;
using Lodge.Domain.Bookings.Events;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Experiences;
using Lodge.Domain.Payouts;
using Lodge.Domain.Payouts.Events;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Lodge.Application.UnitTests.Payments;

public class StripeWebhookTests
{
    private const string WebhookSecret = "whsec_test";
    private const string ConnectWebhookSecret = "whsec_connect";

    private readonly IPayoutRepository _payoutRepository = Substitute.For<IPayoutRepository>();
    private readonly IBookingRepository _bookingRepository = Substitute.For<IBookingRepository>();
    private readonly StripeWebhookCommandHandler _handler;

    public StripeWebhookTests()
    {
        _handler = CreateHandler(new StripeOptions
        {
            SecretKey = "sk_test",
            WebhookSecret = WebhookSecret,
            ConnectWebhookSecret = ConnectWebhookSecret,
        });
    }

    private StripeWebhookCommandHandler CreateHandler(StripeOptions options) =>
        new(
            _bookingRepository,
            _payoutRepository,
            new BookingPayments(
                Substitute.For<IDbContext>(),
                _payoutRepository,
                new BookingPricing(new PricingService(), Options.Create(new PaymentsOptions())),
                Substitute.For<IDateTimeProvider>(),
                NullLogger<BookingPayments>.Instance),
            Substitute.For<IExperienceRepository>(),
            new ExperiencePayments(
                Substitute.For<IDbContext>(),
                Substitute.For<IExperienceRepository>(),
                _payoutRepository,
                Options.Create(new PaymentsOptions()),
                Substitute.For<IDateTimeProvider>(),
                NullLogger<ExperiencePayments>.Instance),
            Options.Create(options),
            NullLogger<StripeWebhookCommandHandler>.Instance);

    [Fact]
    public async Task AccountUpdated_Should_ActivateThePayoutAccount()
    {
        Guid hostId = Guid.NewGuid();
        var account = PayoutAccount.Create(hostId, "acct_123");
        _payoutRepository.GetAccountByExternalIdAsync("acct_123", Arg.Any<CancellationToken>()).Returns(account);

        Result result = await _handler.Handle(Signed(AccountUpdated("acct_123", payoutsEnabled: true)), default);

        result.IsSuccess.Should().BeTrue();
        account.Status.Should().Be(PayoutAccountStatus.Active);
        account.PayoutsEnabled.Should().BeTrue();
        account.DomainEvents.Should().ContainSingle().Which.Should().Be(new PayoutAccountActivatedDomainEvent(hostId));
    }

    [Fact]
    public async Task AccountUpdated_Should_KeepPendingAccounts_AndIgnoreUnknownOnes()
    {
        var account = PayoutAccount.Create(Guid.NewGuid(), "acct_pending");
        _payoutRepository.GetAccountByExternalIdAsync("acct_pending", Arg.Any<CancellationToken>()).Returns(account);

        (await _handler.Handle(Signed(AccountUpdated("acct_pending", payoutsEnabled: false)), default)).IsSuccess.Should().BeTrue();
        (await _handler.Handle(Signed(AccountUpdated("acct_unknown", payoutsEnabled: true)), default)).IsSuccess.Should().BeTrue();

        account.Status.Should().Be(PayoutAccountStatus.Pending);
    }

    [Fact]
    public async Task Webhook_Should_AcceptEventsSignedWithTheConnectSecret()
    {
        // Connect events (account.updated) come from a separate Stripe endpoint with its own signing secret.
        var account = PayoutAccount.Create(Guid.NewGuid(), "acct_connect");
        _payoutRepository.GetAccountByExternalIdAsync("acct_connect", Arg.Any<CancellationToken>()).Returns(account);

        Result result = await _handler.Handle(
            Signed(AccountUpdated("acct_connect", payoutsEnabled: true), ConnectWebhookSecret),
            default);

        result.IsSuccess.Should().BeTrue();
        account.Status.Should().Be(PayoutAccountStatus.Active);
    }

    [Fact]
    public async Task Webhook_Should_WorkWithOnlyTheConnectSecret_AndRejectOtherSecrets()
    {
        StripeWebhookCommandHandler connectOnly = CreateHandler(new StripeOptions { ConnectWebhookSecret = ConnectWebhookSecret });

        (await connectOnly.Handle(Signed(AccountUpdated("acct_unknown", true), ConnectWebhookSecret), default))
            .IsSuccess.Should().BeTrue();
        (await connectOnly.Handle(Signed(AccountUpdated("acct_unknown", true), WebhookSecret), default))
            .Error.Code.Should().Be("Stripe.InvalidSignature");
        (await _handler.Handle(Signed(AccountUpdated("acct_unknown", true), "whsec_other"), default))
            .Error.Code.Should().Be("Stripe.InvalidSignature");
        (await CreateHandler(new StripeOptions()).Handle(Signed(AccountUpdated("acct_unknown", true)), default))
            .Error.Code.Should().Be("Stripe.NotConfigured");
    }

    [Fact]
    public async Task Webhook_Should_RejectInvalidSignatures()
    {
        Result result = await _handler.Handle(
            new StripeWebhookCommand(AccountUpdated("acct_1", true), "t=1,v1=bad"),
            default);

        result.Error.Code.Should().Be("Stripe.InvalidSignature");
    }

    [Fact]
    public async Task PaymentOfACancelledBooking_Should_BeRefunded_OnlyOnce()
    {
        Booking booking = CreateBooking();
        booking.Cancel(DateTime.UtcNow).IsSuccess.Should().BeTrue();
        booking.ClearDomainEvents();
        StripeWebhookCommand webhook = Signed(CheckoutCompleted(booking, booking.TotalPrice.Amount));

        (await _handler.Handle(webhook, default)).IsSuccess.Should().BeTrue();
        (await _handler.Handle(webhook, default)).IsSuccess.Should().BeTrue("Stripe repeats deliveries");

        booking.RefundStatus.Should().Be(RefundStatus.Pending);
        booking.RefundAmount.Should().Be(booking.TotalPrice.Amount);
        booking.DomainEvents.Should().ContainSingle().Which.Should().Be(new BookingRefundRequestedDomainEvent(booking.Id));
    }

    [Fact]
    public async Task PaymentOfAnotherAmount_Should_BeReturned_InsteadOfConfirmingTheBooking()
    {
        Booking booking = CreateBooking();
        booking.ClearDomainEvents();
        decimal outdated = booking.TotalPrice.Amount - 50;

        (await _handler.Handle(Signed(CheckoutCompleted(booking, outdated)), default)).IsSuccess.Should().BeTrue();

        booking.Status.Should().Be(BookingStatus.Reserved);
        booking.DomainEvents.Should().ContainSingle().Which.Should()
            .Be(new UnappliedPaymentReceivedDomainEvent(booking.Id, "pi_test", outdated, "usd"));
    }

    private Booking CreateBooking()
    {
        Apartment apartment = TestApartments.Create();
        DateOnly start = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30);
        DateRange duration = DateRange.Create(start, start.AddDays(2)).Value;
        Booking booking = Booking.Reserve(
            apartment, Guid.NewGuid(), duration, 1, null, DateTime.UtcNow, new PricingService().CalculatePrice(apartment, duration)).Value;
        _bookingRepository.GetByIdAsync(booking.Id, Arg.Any<CancellationToken>()).Returns(booking);

        return booking;
    }

    private static string CheckoutCompleted(Booking booking, decimal amount) =>
        $$"""
        {
          "id": "evt_checkout",
          "object": "event",
          "api_version": "2025-01-27.acacia",
          "created": 1700000000,
          "type": "checkout.session.completed",
          "data": {
            "object": {
              "id": "cs_test",
              "object": "checkout.session",
              "payment_status": "paid",
              "payment_intent": "pi_test",
              "amount_total": {{(long)(amount * 100)}},
              "currency": "usd",
              "metadata": { "bookingId": "{{booking.Id}}" }
            }
          }
        }
        """;

    private static string AccountUpdated(string accountId, bool payoutsEnabled) =>
        $$"""
        {
          "id": "evt_test",
          "object": "event",
          "api_version": "2025-01-27.acacia",
          "created": 1700000000,
          "type": "account.updated",
          "data": {
            "object": {
              "id": "{{accountId}}",
              "object": "account",
              "payouts_enabled": {{(payoutsEnabled ? "true" : "false")}},
              "details_submitted": true
            }
          }
        }
        """;

    private static StripeWebhookCommand Signed(string payload, string secret = WebhookSecret)
    {
        string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        byte[] hash = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes($"{timestamp}.{payload}"));

        return new StripeWebhookCommand(payload, $"t={timestamp},v1={Convert.ToHexStringLower(hash)}");
    }
}
