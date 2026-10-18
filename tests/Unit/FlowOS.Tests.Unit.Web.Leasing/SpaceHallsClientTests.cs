// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Leasing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Leasing;

// #7360 slice 2. The occupancy handler and the rental terms are the real ones; the doubles are the repositories at the module edges. What is pinned is what the
// client DOES with them: one strip of 15 hour cells on the studio's own clock, an hour not offered as an empty cell and never as a free one (owner Q6), a hall that
// is not for rent kept in the list with no free hour and no price (Q7), and the figure under a day summed over all halls (Q3).
public sealed class SpaceHallsClientTests
{
    // Monday 28 Oct 2030, 06:00Z = 08:00 in Kyiv (summer time ended on the 27th, UTC+2): the hours before 08:00 have already begun.
    private static readonly DateTimeOffset Now = new(2030, 10, 28, 6, 0, 0, TimeSpan.Zero);

    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IHallRepository _halls = Substitute.For<IHallRepository>();
    private readonly IRentalTermsRepository _terms = Substitute.For<IRentalTermsRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly ILeasedHostGrantRepository _grants = Substitute.For<ILeasedHostGrantRepository>();
    private readonly Tenant _studio = Tenant.Create(TenantId.New(), "Studio", "studio");

    public SpaceHallsClientTests()
    {
        _studio.UpdateStudioSettings("test", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", GeoCoordinates.Create(50.45, 30.52), Now);
        _tenants.FindAsync(_studio.Id, Arg.Any<CancellationToken>()).Returns(_studio);
        _slots.GetOverlappingAsync(default, default, default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<ScheduleSlot>>([]));
        _grants.ListForHallAsync(default, default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<LeasedHostGrant>>([]));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private Hall GivenHall(string name, bool rentable, RentalHours? hours = null)
    {
        var hall = Hall.Create(_studio.Id, name, 14);
        _halls.FindAsync(hall.Id, _studio.Id, Arg.Any<CancellationToken>()).Returns(hall);
        if (rentable)
            _terms.ResolveAsync(_studio.Id, hall.Id.Value, Arg.Any<CancellationToken>()).Returns(
                RentalTerms.Create(
                    _studio.Id, hall.Id.Value, 30_000, 40_000,
                    // The evening must lie inside the hours offered (DEC-284), so a narrower day takes a narrower evening.
                    hours is null ? RentalTerms.DefaultEveningFrom : new TimeOnly(15, 0), hours is null ? RentalTerms.DefaultEveningToMinutes : 18 * 60, false,
                    ConfirmationMode.Manual, 24, [], hours ?? RentalHours.AllDay, true, Now));
        return hall;
    }

    private SpaceHallsClient Client(params Hall[] halls)
    {
        _halls.GetByTenantAsync(_studio.Id, Arg.Any<CancellationToken>()).Returns(halls);
        var services = new ServiceCollection();
        services.AddSingleton(_tenants);
        services.AddSingleton(_halls);
        services.AddSingleton(_terms);
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddSingleton(new GetHallOccupancyHandler(_halls, _slots, _grants));
        return new SpaceHallsClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task ASpaceWithNoHall_HasNone()
    {
        Assert.False(await Client().HasHallsAsync(_studio.Id, CancellationToken.None));
    }

    [Fact]
    public async Task ASpaceWithAHall_HasHalls()
    {
        Assert.True(await Client(GivenHall("Light hall", rentable: true)).HasHallsAsync(_studio.Id, CancellationToken.None));
    }

    [Fact]
    public async Task TheWeekStartsToday_OnTheStudiosCalendar_AndRunsSevenDays()
    {
        var overview = await Client(GivenHall("Light hall", rentable: true)).GetAsync(_studio.Id, CancellationToken.None);

        Assert.Equal(new DateOnly(2030, 10, 28), overview.Dates[0]);
        Assert.Equal(7, overview.Dates.Count);
        Assert.Equal(7, Assert.Single(overview.Halls).Days.Count);
    }

    [Fact]
    public async Task TheStrip_IsFifteenHourCells_AndAnHourAlreadyBegunIsEmpty_NotFree()
    {
        var overview = await Client(GivenHall("Light hall", rentable: true)).GetAsync(_studio.Id, CancellationToken.None);

        var today = overview.Halls[0].Days[0];
        Assert.Equal(15, today.Cells.Count);
        Assert.Equal(HallCell.Empty, today.Cells[0]);
        Assert.All(today.Cells.Skip(1), c => Assert.Equal(HallCell.Free, c));
    }

    [Fact]
    public async Task AnHourOutsideTheRentalHours_IsAnEmptyCell()
    {
        var nineToEighteen = RentalHours.Of(Enumerable.Range(0, 7).Select(d => ((DayOfWeek)d, 9 * 60, 18 * 60)));

        var overview = await Client(GivenHall("Light hall", rentable: true, nineToEighteen)).GetAsync(_studio.Id, CancellationToken.None);

        var tomorrow = overview.Halls[0].Days[1].Cells;
        Assert.Equal(HallCell.Empty, tomorrow[1]);
        Assert.Equal(HallCell.Free, tomorrow[2]);
        Assert.Equal(HallCell.Free, tomorrow[10]);
        Assert.Equal(HallCell.Empty, tomorrow[11]);
    }

    [Fact]
    public async Task AHallNotForRent_IsListed_WithNoFreeHourAndNoPrice()
    {
        var overview = await Client(GivenHall("Chamber hall", rentable: false)).GetAsync(_studio.Id, CancellationToken.None);

        var hall = Assert.Single(overview.Halls);
        Assert.False(hall.Rentable);
        Assert.Equal(0, hall.HourPriceKopecks);
        Assert.All(hall.Days, d => Assert.All(d.Cells, c => Assert.NotEqual(HallCell.Free, c)));
        Assert.All(hall.Days, d => Assert.Equal(0, d.FreeHours));
    }

    [Fact]
    public async Task TheFigureOfADay_IsTheSumOfFreeHoursOverAllHalls()
    {
        var overview = await Client(GivenHall("Light hall", rentable: true), GivenHall("Second hall", rentable: true), GivenHall("Chamber hall", rentable: false))
            .GetAsync(_studio.Id, CancellationToken.None);

        var tomorrow = overview.Dates[1];
        Assert.Equal(15 + 15, overview.FreeHoursOf(tomorrow));
        Assert.Equal(overview.Halls[0].Days[0].FreeHours + overview.Halls[1].Days[0].FreeHours, overview.FreeHoursOf(overview.Dates[0]));
    }

    [Fact]
    public async Task TheFigureOfADay_CountsOnlyTheHoursTheStripShows()
    {
        var sixToTwentyThree = RentalHours.Of(Enumerable.Range(0, 7).Select(d => ((DayOfWeek)d, 6 * 60, 23 * 60)));

        var overview = await Client(GivenHall("Wide hall", rentable: true, sixToTwentyThree)).GetAsync(_studio.Id, CancellationToken.None);

        // 17 hours are offered and free tomorrow, 15 of them lie in 07–22: the day says 15, as many cells as the strip draws free.
        var tomorrow = overview.Halls[0].Days[1];
        Assert.Equal(15, tomorrow.Cells.Count(c => c == HallCell.Free));
        Assert.Equal(15, tomorrow.FreeHours);
        Assert.Equal(15, overview.FreeHoursOf(overview.Dates[1]));
    }

    [Fact]
    public async Task AStudioThatIsGone_IsRefusedWithItsCode()
    {
        var unknown = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Client().GetAsync(unknown, CancellationToken.None));

        Assert.Equal("hall_rental.hall_not_rentable", ex.Message);
    }
}
