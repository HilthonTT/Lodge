using Lodge.Application.Abstractions.Behaviors;
using Lodge.Application.Abstractions.Caching;
using Lodge.Application.Apartments.GetById;
using Lodge.Application.Bookings.Reserve;
using Lodge.Contracts.Apartments;
using Lodge.Domain.Core.Primitives;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Lodge.Application.UnitTests.Behaviors;

public class CachingBehaviorTests
{
    private readonly ICacheService _cache = Substitute.For<ICacheService>();

    [Fact]
    public async Task Query_Should_RunWithoutTheCache_WhenItIsUnavailable()
    {
        _cache.GetAsync<Result<ApartmentResponse>>(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("down"));
        _cache.SetAsync<Result<ApartmentResponse>>(default!, default!, default, default)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("down"));
        var apartment = new ApartmentResponse();
        var behavior = new QueryCachingPipelineBehavior<GetApartmentByIdQuery, Result<ApartmentResponse>>(
            _cache,
            NullLogger<QueryCachingPipelineBehavior<GetApartmentByIdQuery, Result<ApartmentResponse>>>.Instance);

        Result<ApartmentResponse> result = await behavior.Handle(
            new GetApartmentByIdQuery(Guid.NewGuid()),
            _ => Task.FromResult(Result.Success(apartment)),
            default);

        result.Value.Should().BeSameAs(apartment);
    }

    [Fact]
    public async Task CommittedCommand_Should_Succeed_AndInvalidate_WhenTheClientIsGoneOrTheCacheFails()
    {
        var invalidator = new CacheInvalidator();
        invalidator.InvalidateOnCommit("first");
        invalidator.InvalidateOnCommit("second");
        _cache.RemoveAsync("first", Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("down"));
        var behavior = new CacheInvalidationPipelineBehavior<ReserveBookingCommand, Result<Guid>>(
            invalidator,
            _cache,
            NullLogger<CacheInvalidationPipelineBehavior<ReserveBookingCommand, Result<Guid>>>.Instance);
        var command = new ReserveBookingCommand(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2030, 1, 1), new DateOnly(2030, 1, 3), GuestCount: 1);

        Result<Guid> result = await behavior.Handle(
            command,
            _ => Task.FromResult(Result.Success(Guid.NewGuid())),
            new CancellationToken(canceled: true));

        result.IsSuccess.Should().BeTrue();
        await _cache.Received(1).RemoveAsync("second", CancellationToken.None);
    }
}
