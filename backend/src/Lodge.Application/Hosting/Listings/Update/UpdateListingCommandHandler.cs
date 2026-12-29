using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Abstractions.Storage;
using Lodge.Domain.Apartments;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Hosting.Listings.Update;

internal sealed class UpdateListingCommandHandler(
    IHostAccess hostAccess,
    IApartmentRepository apartmentRepository,
    IBlobService blobService,
    ICacheInvalidator cacheInvalidator) : ICommandHandler<UpdateListingCommand>
{
    public async Task<Result> Handle(UpdateListingCommand request, CancellationToken cancellationToken)
    {
        var managed = await HostListings.GetManagedAsync(hostAccess, apartmentRepository, request.ApartmentId, cancellationToken);

        if (managed.IsFailure)
        {
            return managed;
        }

        (HostCaller caller, Apartment apartment) = managed.Value;

        Result<ListingDetails> details = ListingMapper.ToDetails(request.Listing);

        if (details.IsFailure)
        {
            return details;
        }

        Result result = apartment.Update(details.Value);

        if (result.IsFailure)
        {
            return result;
        }

        Result<List<ApartmentImage>> images = await ListingMapper.ResolveImagesAsync(
            blobService,
            apartment,
            request.Listing.ImageIds,
            caller.UserId,
            cancellationToken);

        if (images.IsFailure)
        {
            return images;
        }

        result = apartment.SetImages(images.Value);

        if (result.IsFailure)
        {
            return result;
        }

        if (request.Listing.IsListed is bool isListed)
        {
            apartment.SetListed(isListed);
        }

        cacheInvalidator.InvalidateOnCommit(CacheKeys.Apartments.GetById(apartment.Id));

        return Result.Success();
    }
}
