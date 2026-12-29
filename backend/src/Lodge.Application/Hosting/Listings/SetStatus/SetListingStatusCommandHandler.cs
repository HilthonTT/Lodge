using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Domain.Apartments;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Hosting.Listings.SetStatus;

internal sealed class SetListingStatusCommandHandler(
    IHostAccess hostAccess,
    IApartmentRepository apartmentRepository,
    ICacheInvalidator cacheInvalidator) : ICommandHandler<SetListingStatusCommand>
{
    public async Task<Result> Handle(SetListingStatusCommand request, CancellationToken cancellationToken)
    {
        var managed = await HostListings.GetManagedAsync(hostAccess, apartmentRepository, request.ApartmentId, cancellationToken);

        if (managed.IsFailure)
        {
            return managed;
        }

        Apartment apartment = managed.Value.Apartment;

        apartment.SetListed(request.IsListed);

        cacheInvalidator.InvalidateOnCommit(CacheKeys.Apartments.GetById(apartment.Id));

        return Result.Success();
    }
}
