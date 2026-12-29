using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Domain.Apartments;
using Lodge.Domain.Bookings;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Hosting.Listings.Delete;

internal sealed class DeleteListingCommandHandler(
    IHostAccess hostAccess,
    IApartmentRepository apartmentRepository,
    IBookingRepository bookingRepository,
    IDateTimeProvider dateTimeProvider,
    ICacheInvalidator cacheInvalidator) : ICommandHandler<DeleteListingCommand>
{
    public async Task<Result> Handle(DeleteListingCommand request, CancellationToken cancellationToken)
    {
        var managed = await HostListings.GetManagedAsync(hostAccess, apartmentRepository, request.ApartmentId, cancellationToken);

        if (managed.IsFailure)
        {
            return managed;
        }

        Apartment apartment = managed.Value.Apartment;

        DateTime utcNow = dateTimeProvider.UtcNow;

        if (await bookingRepository.HasUpcomingBookingsAsync(apartment.Id, DateOnly.FromDateTime(utcNow), cancellationToken))
        {
            return Result.Failure(ApartmentErrors.HasUpcomingBookings);
        }

        apartment.Delete(utcNow);

        cacheInvalidator.InvalidateOnCommit(CacheKeys.Apartments.GetById(apartment.Id));

        return Result.Success();
    }
}
