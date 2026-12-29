using Lodge.Application.Abstractions.App;
using Lodge.Application.Abstractions.Authentication;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Core.Errors;
using Lodge.Application.Payments;
using Lodge.Application.Stripe;
using Lodge.Contracts.Payments;
using Lodge.Domain.Core.Primitives;
using Lodge.Domain.Experiences;
using Lodge.Domain.Users;
using Microsoft.Extensions.Options;

namespace Lodge.Application.Experiences.Checkout;

internal sealed class ExperienceCheckoutCommandHandler(
    IUserIdentifierProvider userIdentifierProvider,
    IUserRepository userRepository,
    IExperienceRepository experienceRepository,
    StripeCheckoutSessions checkoutSessions,
    IPaymentModeProvider paymentModeProvider,
    IOptions<AppOptions> appOptions) : ICommandHandler<ExperienceCheckoutCommand, CheckoutResponse>
{
    internal const string ExperienceBookingIdMetadataKey = "experienceBookingId";

    public async Task<Result<CheckoutResponse>> Handle(ExperienceCheckoutCommand request, CancellationToken cancellationToken)
    {
        bool simulated = paymentModeProvider.Mode == PaymentMode.Simulated;

        if (!simulated && !checkoutSessions.IsConfigured)
        {
            return Result.Failure<CheckoutResponse>(StripeErrors.NotConfigured);
        }

        Guid userId = userIdentifierProvider.UserId;

        ExperienceBooking? booking = await experienceRepository.GetBookingAsync(request.ExperienceBookingId, cancellationToken);

        if (booking is null || booking.GuestId != userId)
        {
            return Result.Failure<CheckoutResponse>(ExperienceBookingErrors.NotFound(request.ExperienceBookingId));
        }

        if (booking.Status != ExperienceBookingStatus.Reserved)
        {
            return Result.Failure<CheckoutResponse>(ExperienceBookingErrors.NotReserved);
        }

        if (simulated)
        {
            return new CheckoutResponse(
                appOptions.Value.FrontendUrl($"checkout/simulated?experienceBookingId={booking.Id}"));
        }

        User user = (await userRepository.GetByIdAsync(userId, cancellationToken))!;
        Experience? experience = await experienceRepository.GetByIdAsync(booking.ExperienceId, cancellationToken);

        string url = await checkoutSessions.CreateAsync(
            new CheckoutItem(
                booking.Id,
                user.Email.Value,
                booking.TotalPrice,
                booking.Currency,
                experience?.Title ?? "Experience",
                $"{booking.SessionStartsAtUtc:yyyy-MM-dd HH:mm} UTC – {booking.GuestCount} guest(s)",
                new Dictionary<string, string>
                {
                    [ExperienceBookingIdMetadataKey] = booking.Id.ToString(),
                    ["userId"] = userId.ToString(),
                }),
            cancellationToken);

        return new CheckoutResponse(url);
    }
}
