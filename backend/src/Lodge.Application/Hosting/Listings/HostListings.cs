using Lodge.Domain.Apartments;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Hosting.Listings;

/// <summary>
/// Loads a listing the caller hosts (or any listing for admins).
/// </summary>
internal static class HostListings
{
    public static async Task<Result<(HostCaller Caller, Apartment Apartment)>> GetManagedAsync(
        IHostAccess hostAccess,
        IApartmentRepository apartmentRepository,
        Guid apartmentId,
        CancellationToken cancellationToken)
    {
        Result<HostCaller> caller = await hostAccess.GetCallerAsync(cancellationToken);

        if (caller.IsFailure)
        {
            return Result.Failure<(HostCaller, Apartment)>(caller.Error);
        }

        Apartment? apartment = await apartmentRepository.GetByIdAsync(apartmentId, cancellationToken);

        if (apartment is null)
        {
            return Result.Failure<(HostCaller, Apartment)>(ApartmentErrors.NotFound(apartmentId));
        }

        Result access = caller.Value.EnsureCanManage(apartment);

        return access.IsFailure
            ? Result.Failure<(HostCaller, Apartment)>(access.Error)
            : (caller.Value, apartment);
    }
}
