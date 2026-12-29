using System.Net;
using Lodge.Application.Payments;
using Stripe;

namespace Lodge.Application.UnitTests.Payments;

public class PaymentFailuresTests
{
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]
    [InlineData(HttpStatusCode.TooManyRequests, true)]
    [InlineData(HttpStatusCode.Conflict, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    [InlineData(HttpStatusCode.PaymentRequired, false)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public void StripeErrors_Should_BeTransient_OnlyWhenTheRequestWasNotRejected(HttpStatusCode statusCode, bool expected) =>
        PaymentFailures.IsTransient(new StripeException(statusCode, new StripeError(), "error"), default).Should().Be(expected);

    [Fact]
    public void NetworkErrorsAndTimeouts_Should_BeTransient_ButNotAShutdown()
    {
        PaymentFailures.IsTransient(new HttpRequestException(), default).Should().BeTrue();
        PaymentFailures.IsTransient(new TaskCanceledException(), default).Should().BeTrue();
        PaymentFailures.IsTransient(new TaskCanceledException(), new CancellationToken(canceled: true)).Should().BeFalse();
        PaymentFailures.IsTransient(new InvalidOperationException(), default).Should().BeFalse();
    }
}
