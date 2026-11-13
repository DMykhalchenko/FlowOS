// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #7361 slice 1. The doubles are the repositories at the module edges (NSubstitute: the handler composes three modules, so there is no real
// aggregate to run it through); the handlers under test, and the rental/occupancy arithmetic, are the real ones.
public sealed class FindFreeHallsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 6, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 10, 20);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();
    private readonly IStudioHallDirectory _directory = Substitute.For<IStudioHallDirectory>();
    private readonly IPlanQuotaQuery _quota = Substitute.For<IPlanQuotaQuery>();
    private readonly IHallRepository _halls = Substitute.For<IHallRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly ILeasedHostGrantRepository _grants = Substitute.For<ILeasedHostGrantRepository>();
    private readonly IPlaceCharacteristicsRepository _places = Substitute.For<IPlaceCharacteristicsRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly List<Tenant> _studios = [];

    public FindFreeHallsHandlerTests()
    {
        _tenants.ListActiveWithCoordinatesAsync(Arg.Any<CancellationToken>()).Returns(_ => _studios.ToList());
        _quota.LimitAsync(Arg.Any<TenantId>(), Arg.Any<QuotaKind>(), Arg.Any<CancellationToken>()).Returns((int?)null);
        _slots.GetOverlappingAsync(default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<ScheduleSlot>>([]));
        _grants.ListForHallAsync(default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<LeasedHostGrant>>([]));
        _profiles.FindByActorAsync(Teacher, Arg.Any<CancellationToken>()).Returns(PractitionerProfile.Create(Teacher, "Anna"));
    }

    private FindFreeHallsHandler Handler() => new(
        _tenants,
        new ListOfferedHallsHandler(_terms, _directory, _quota),
        _halls,
        new GetHallOccupancyHandler(_halls, _slots, _grants),
        new GetPlaceAmenitiesHandler(_places),
        new GetOwnPractitionerProfileHandler(_profiles));

    private static FindFreeHallsQuery Search(double lat = 50.45, double lon = 30.52, double radiusKm = 20, int minutes = 120, PlatformActorId? by = null)
        => new(by ?? Teacher, GeoCoordinates.Create(lat, lon), radiusKm, Day, minutes, null, Now);

    // A studio near the origin with one hall, and — when rentable is not null — the hall's own terms row (DEC-381: a hall is for rent by ITS row; the studio's row never makes one rentable).
    private (Tenant Studio, Hall Hall) AddStudio(string name, double lat, double lon, bool? rentable, long hourPrice = 30_000)
    {
        var studio = Tenant.Create(TenantId.New(), name, name.ToLowerInvariant());
        studio.UpdateStudioSettings("test", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(lat, lon), Now);
        _studios.Add(studio);

        var hall = Hall.Create(studio.Id, $"{name} hall", 12);
        _halls.GetByTenantAsync(studio.Id, Arg.Any<CancellationToken>()).Returns([hall]);
        _halls.FindAsync(hall.Id, studio.Id, Arg.Any<CancellationToken>()).Returns(hall);
        _directory.ListHallIdsAsync(studio.Id, Arg.Any<CancellationToken>()).Returns([hall.Id.Value]);

        IReadOnlyList<RentalTerms> rows = rentable is { } on
            ? [RentalTerms.Create(studio.Id, hall.Id.Value, hourPrice, hourPrice, RentalTerms.DefaultEveningFrom, RentalHours.MinutesInDay, false, ConfirmationMode.Auto, 24, [], RentalHours.AllDay, on, Now)]
            : [];
        _terms.ListForTenantAsync(studio.Id, Arg.Any<CancellationToken>()).Returns(rows);

        return (studio, hall);
    }

    [Fact]
    public async Task OffersAHallTheStudioPutUpForRent_WithTheStudiosOwnPriceAndTheDistance()
    {
        var (studio, hall) = AddStudio("Lotus", 50.46, 30.53, rentable: true, hourPrice: 45_000);

        var found = Assert.Single(await Handler().HandleAsync(Search(), CancellationToken.None));

        Assert.Equal(studio.Id.Value, found.LandlordTenantId);
        Assert.Equal(hall.Id.Value, found.HallId);
        Assert.Equal(45_000, found.HourPriceKopecks);
        Assert.InRange(found.DistanceKm, 0.5, 3);
        Assert.NotEmpty(found.FreeStartsUtc);
    }

    [Fact]
    public async Task AStudioThatDidNotTurnRentOn_IsNotInTheList()
    {
        AddStudio("Private", 50.451, 30.521, rentable: false);

        Assert.Empty(await Handler().HandleAsync(Search(), CancellationToken.None));
    }

    [Fact]
    public async Task AHallWithNoRentalTermsAtAll_IsNotInTheList()
    {
        AddStudio("Unset", 50.451, 30.521, rentable: null);

        Assert.Empty(await Handler().HandleAsync(Search(), CancellationToken.None));
    }

    [Fact]
    public async Task ARentableStudioDoesNotLiftAnotherStudiosHallIntoTheList()
    {
        var (open, openHall) = AddStudio("Open", 50.46, 30.53, rentable: true);
        AddStudio("Closed", 50.461, 30.531, rentable: false);

        var found = Assert.Single(await Handler().HandleAsync(Search(), CancellationToken.None));

        Assert.Equal(open.Id.Value, found.LandlordTenantId);
        Assert.Equal(openHall.Id.Value, found.HallId);
    }

    [Fact]
    public async Task AHallBeyondThePlansRentableLimit_IsNotOffered()
    {
        var (studio, _) = AddStudio("Capped", 50.46, 30.53, rentable: true);
        _quota.LimitAsync(studio.Id, QuotaKind.RentableHalls, Arg.Any<CancellationToken>()).Returns(0);

        Assert.Empty(await Handler().HandleAsync(Search(), CancellationToken.None));
    }

    [Fact]
    public async Task AStudioTheSearcherRunsAsHost_IsNotOfferedBack_ButOneWhereTheyOnlyTeachIs()
    {
        var (mine, _) = AddStudio("Mine", 50.451, 30.521, rentable: true);
        var (other, _) = AddStudio("Other", 50.46, 30.53, rentable: true);

        var found = Assert.Single(await Handler().HandleAsync(Search() with { OwnStudios = [mine.Id] }, CancellationToken.None));

        Assert.Equal(other.Id.Value, found.LandlordTenantId);
    }

    [Fact]
    public async Task TheHallsOwnPhotoTravelsWithTheResult()
    {
        var (_, hall) = AddStudio("Lotus", 50.46, 30.53, rentable: true);
        hall.Update(hall.Name, hall.Capacity, null, "https://cdn.example/hall.jpg", hall.DisciplinesWelcomed);

        var found = Assert.Single(await Handler().HandleAsync(Search(), CancellationToken.None));

        Assert.Equal("https://cdn.example/hall.jpg", found.HallPhotoUrl);
    }

    [Fact]
    public async Task AStudioOutsideTheRadius_IsNotInTheList()
    {
        AddStudio("Lviv", 49.84, 24.03, rentable: true);

        Assert.Empty(await Handler().HandleAsync(Search(radiusKm: 20), CancellationToken.None));
    }

    [Fact]
    public async Task TheNearerHallComesFirst()
    {
        AddStudio("Far", 50.55, 30.52, rentable: true);
        var (near, _) = AddStudio("Near", 50.451, 30.521, rentable: true);

        var found = await Handler().HandleAsync(Search(), CancellationToken.None);

        Assert.Equal(2, found.Count);
        Assert.Equal(near.Id.Value, found[0].LandlordTenantId);
    }

    [Fact]
    public async Task OnlyAPersonWithAPractitionerProfileMaySearch()
    {
        AddStudio("Lotus", 50.46, 30.53, rentable: true);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(Search(by: PlatformActorId.New()), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.HallSearch.PractitionerRequired, ex.Message);
    }

    [Theory]
    [InlineData(0, DomainErrorCodes.HallSearch.DurationInvalid)]
    [InlineData(30, DomainErrorCodes.HallSearch.DurationInvalid)]
    [InlineData(100, DomainErrorCodes.HallSearch.DurationInvalid)]
    [InlineData(9 * 60, DomainErrorCodes.HallSearch.DurationInvalid)]
    public async Task ADurationOutsideOneToEightHoursOrOffTheHalfHourStepIsRefused(int minutes, string code)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Search(minutes: minutes), CancellationToken.None));

        Assert.Equal(code, ex.Message);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(0)]
    [InlineData(101)]
    public async Task ARadiusThatIsNotAFiniteNumberUpToTheLimitIsRefused(double radiusKm)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(Search(radiusKm: radiusKm), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.HallSearch.RadiusInvalid, ex.Message);
    }

    [Fact]
    public async Task ADayBeyondTwoWeeksIsRefused()
    {
        var query = Search() with { Date = DateOnly.FromDateTime(Now.UtcDateTime).AddDays(15) };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Handler().HandleAsync(query, CancellationToken.None));

        Assert.Equal(DomainErrorCodes.HallSearch.DateOutOfRange, ex.Message);
    }
}
