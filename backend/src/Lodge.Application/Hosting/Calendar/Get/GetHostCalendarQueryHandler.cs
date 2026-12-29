using System.Data;
using Lodge.Application.Abstractions.Data;
using Lodge.Application.Abstractions.Messaging;
using Lodge.Application.Apartments;
using Lodge.Application.Hosting.Listings;
using Lodge.Contracts.Apartments;
using Lodge.Domain.Apartments;
using Lodge.Domain.Core.Primitives;

namespace Lodge.Application.Hosting.Calendar.Get;

internal sealed class GetHostCalendarQueryHandler(
    IHostAccess hostAccess,
    IApartmentRepository apartmentRepository,
    IDbConnectionFactory factory,
    IDateTimeProvider dateTimeProvider) : IQueryHandler<GetHostCalendarQuery, List<HostCalendarDayResponse>>
{
    public async Task<Result<List<HostCalendarDayResponse>>> Handle(
        GetHostCalendarQuery request,
        CancellationToken cancellationToken)
    {
        var managed = await HostListings.GetManagedAsync(hostAccess, apartmentRepository, request.ApartmentId, cancellationToken);

        if (managed.IsFailure)
        {
            return Result.Failure<List<HostCalendarDayResponse>>(managed.Error);
        }

        Apartment apartment = managed.Value.Apartment;

        using IDbConnection connection = await factory.GetOpenConnectionAsync(cancellationToken);

        ApartmentQueries.ListingNights nights =
            await ApartmentQueries.GetNightsAsync(connection, apartment.Id, request.From, request.To);

        DateOnly today = DateOnly.FromDateTime(dateTimeProvider.UtcNow);

        return ApartmentQueries.BuildCalendar(apartment, nights, request.From, request.To, today)
            .Select(night => new HostCalendarDayResponse(
                night.Date,
                night.Available,
                night.Blocked,
                night.Booked,
                night.Price,
                night.CustomPrice))
            .ToList();
    }
}
