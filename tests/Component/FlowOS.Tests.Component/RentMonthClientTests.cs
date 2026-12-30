// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13165 (D52-P13) — the numbers of «Оренда за місяць», read by the real client over the real aggregates: the sums are the charges, the hours and the classes are what took place.
public sealed class RentMonthClientTests
{
    private static readonly TenantId Landlord = TenantId.New();
    private static readonly DateTimeOffset Before = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);
    // 28 October 2026, noon in Kyiv (UTC+2 since the 25th).
    private static readonly DateTimeOffset Now = new(2026, 10, 28, 10, 0, 0, TimeSpan.Zero);

    private readonly Hall _bright = Hall.Create(Landlord, "Світлий зал", 12);
    private readonly Hall _small = Hall.Create(Landlord, "Малий зал", 6);
    private readonly List<RentCharge> _charges = [];
    private readonly List<HallRentalRequest> _requests = [];
    private readonly List<ScheduleSlot> _slots = [];
    private readonly Dictionary<Guid, int> _present = [];

    private sealed class At(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private RentMonthClient Client()
    {
        var charges = Substitute.For<IRentChargeRepository>();
        charges.ListForLandlordAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);
        charges.ListForLandlordAsync(Landlord, Arg.Any<CancellationToken>()).Returns(_charges);
        var requests = Substitute.For<IHallRentalRequestRepository>();
        requests.ListForLandlordAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);
        requests.ListForLandlordAsync(Landlord, Arg.Any<CancellationToken>()).Returns(_requests);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.GetInWindowAsync(Arg.Any<TenantId>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<TenantId>() == Landlord
                ? _slots.Where(s => s.TimeRange!.Value.StartUtc >= call.ArgAt<DateTimeOffset>(1) && s.TimeRange!.Value.StartUtc <= call.ArgAt<DateTimeOffset>(2)).ToList()
                : []);
        var occurrences = Substitute.For<IActOccurrenceRepository>();
        occurrences.CountPresentStudentsBySlotsAsync(Landlord, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => _present.Where(p => call.Arg<IReadOnlyCollection<Guid>>().Contains(p.Key)).ToDictionary());
        var halls = Substitute.For<IHallRepository>();
        halls.GetByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns([]);
        halls.GetByTenantAsync(Landlord, Arg.Any<CancellationToken>()).Returns([_bright, _small]);
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(Landlord, Arg.Any<CancellationToken>()).Returns(Tenant.Create(Landlord, "Простір Дихання", "dyhannia"));

        return new RentMonthClient(new ServiceCollection()
            .AddSingleton(charges).AddSingleton(requests).AddSingleton(slots).AddSingleton(occurrences).AddSingleton(halls).AddSingleton(tenants)
            .AddSingleton(new StudioTime(new ConfigurationBuilder().Build(), new At(Now)))
            .BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    // A confirmed window with its charge; the price 0 raises none, as in the product.
    private HallRentalRequest Rental(Hall hall, DateTimeOffset start, int hours, long price, Action<RentCharge>? then = null)
    {
        var request = HallRentalRequest.Request(Landlord, PlatformActorId.New(), hall.Id.Value, start, start.AddHours(hours), 24, Before);
        var lease = HostLeaseId.New();
        request.Confirm(price, lease, Before);
        _requests.Add(request);
        if (price == 0)
            return request;

        var charge = RentCharge.RecordForRental(Landlord, RentPayer.Practitioner(request.RequesterActorId), lease, request.Id.Value, price, Before);
        then?.Invoke(charge);
        _charges.Add(charge);
        return request;
    }

    private ScheduleSlot Lesson(Hall hall, DateTimeOffset start, int? present, bool ofTheSpace = false)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Landlord, "Віньяса", new TimeRange(start, start.AddHours(1)), 6, "yoga", hall.Id,
            ownedBy: ofTheSpace ? null : SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking(nowUtc: start.AddDays(-1));
        _slots.Add(slot);
        if (present is { } count)
            _present[slot.Id.Value] = count;
        return slot;
    }

    private static DateTimeOffset Oct(int day, int hourUtc) => new(2026, 10, day, hourUtc, 0, 0, TimeSpan.Zero);

    private Task<RentMonthDto> October() => Client().GetAsync(Landlord, 2026, 10, CancellationToken.None);

    [Fact]
    public async Task TheSums_AreTheChargesOfTheMonth_ByHall_WithoutTheWaivedAndTheCancelledInTime()
    {
        Rental(_bright, Oct(5, 15), 2, 60_000, c => c.Settle(Now));
        Rental(_bright, Oct(12, 15), 2, 45_000);
        Rental(_small, Oct(6, 15), 1, 20_000, c => c.Settle(Now));
        Rental(_small, Oct(7, 15), 1, 30_000, c => c.Waive("goodwill", Now));
        Rental(_small, Oct(8, 15), 1, 40_000, c => c.Cancel("rental.cancelled_in_time", Now));

        var month = await October();

        var owed = _charges.Where(c => c.Status is RentChargeStatus.Due or RentChargeStatus.Settled).ToList();
        Assert.Equal(owed.Sum(c => c.AmountKopecks), month.SumKopecks);
        Assert.Equal((80_000, 45_000), (month.ReceivedKopecks, month.DueKopecks));
        Assert.Equal([("Світлий зал", 105_000L), ("Малий зал", 20_000L)], month.Halls.Select(h => (h.Name, h.SumKopecks)));
        Assert.Equal(("Простір Дихання", true), (month.SpaceName, month.IsCurrent));
    }

    [Fact]
    public async Task ALateCancellation_IsMoney_ButNeitherHoursNorAClass()
    {
        var request = Rental(_bright, Oct(5, 15), 2, 60_000, c => c.MarkLateCancelled("rental.late_cancel", Before));
        request.Cancel(RentalParty.Requester, "rental.late_cancel", Oct(5, 1));

        var hall = Assert.Single((await October()).Halls);

        Assert.Equal((60_000L, TimeSpan.Zero, 0), (hall.DueKopecks, hall.Rented, hall.Classes));
    }

    [Fact]
    public async Task TheHours_AreWhatTookPlace_AFreeWindowToo_AndNotTheOneStillAhead()
    {
        Rental(_bright, Oct(5, 15), 2, 60_000);
        Rental(_bright, Oct(9, 15), 3, 0);
        Rental(_bright, Oct(30, 15), 4, 90_000);

        var hall = Assert.Single((await October()).Halls);

        Assert.Equal(TimeSpan.FromHours(5), hall.Rented);
        Assert.Equal(150_000, hall.SumKopecks);
    }

    [Fact]
    public async Task AClassInsideARentedWindow_AddsNoHours_AndOneUnderALease_AddsItsOwn()
    {
        Rental(_bright, Oct(5, 15), 3, 60_000);
        Lesson(_bright, Oct(5, 16), 8);
        var leased = Lesson(_bright, Oct(6, 16), 5);
        _charges.Add(RentCharge.Record(Landlord, RentPayer.Practitioner(PlatformActorId.New()), HostLeaseId.New(), $"slot-{leased.Id.Value}", 25_000, Before));

        var hall = Assert.Single((await October()).Halls);

        Assert.Equal((TimeSpan.FromHours(4), 2, 13, 85_000L), (hall.Rented, hall.Classes, hall.People, hall.SumKopecks));
    }

    [Fact]
    public async Task PeopleAreCountedFromClosedClasses_AndAClassOfFewerThanThree_IsNamedNotCounted()
    {
        Lesson(_small, Oct(5, 15), 3);
        Lesson(_small, Oct(6, 15), 2);
        Lesson(_small, Oct(7, 15), 0);
        Lesson(_small, Oct(8, 15), null);

        var hall = Assert.Single((await October()).Halls);

        Assert.Equal((4, 3, 2), (hall.Classes, hall.People, hall.SmallClasses));
    }

    [Fact]
    public async Task TheSpacesOwnClasses_AndACancelledOne_AreNotARental()
    {
        Lesson(_bright, Oct(5, 15), 9, ofTheSpace: true);
        Lesson(_bright, Oct(6, 15), 9).Cancel("schedule.cancelled_by_host", Oct(5, 1));

        Assert.Empty((await October()).Halls);
    }

    [Fact]
    public async Task TheMonth_IsTheMonthOfTheSpace_AcrossTheClockChange()
    {
        // 30 September 21:30Z is 1 October 00:30 in Kyiv (+3); 31 October 22:00Z is 1 November 00:00 (+2).
        Rental(_bright, new DateTimeOffset(2026, 9, 30, 21, 30, 0, TimeSpan.Zero), 1, 10_000);
        Rental(_bright, new DateTimeOffset(2026, 9, 30, 20, 30, 0, TimeSpan.Zero), 1, 20_000);
        Rental(_bright, new DateTimeOffset(2026, 10, 31, 21, 30, 0, TimeSpan.Zero), 1, 40_000);
        Rental(_bright, new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero), 1, 80_000);

        Assert.Equal(50_000, (await October()).SumKopecks);
        Assert.Equal(20_000, (await Client().GetAsync(Landlord, 2026, 9, CancellationToken.None)).SumKopecks);
    }

    [Fact]
    public async Task AHallThatIsGone_KeepsItsMoneyInTheTotal()
    {
        Rental(Hall.Create(Landlord, "Старий зал", 4), Oct(5, 15), 1, 30_000);

        var hall = Assert.Single((await October()).Halls);

        Assert.Equal((string.Empty, 30_000L), (hall.Name, hall.SumKopecks));
    }

    [Fact]
    public async Task AClassUnderALeaseThatNamedNoHall_IsCountedInARowOfItsOwn()
    {
        var start = Oct(6, 15);
        var slot = ScheduleSlot.CreateHistoricalFixture(Landlord, "Віньяса", new TimeRange(start, start.AddHours(1)), 6, "yoga", hallId: null, ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking(nowUtc: start.AddDays(-1));
        _slots.Add(slot);
        _present[slot.Id.Value] = 4;
        _charges.Add(RentCharge.Record(Landlord, RentPayer.Practitioner(PlatformActorId.New()), HostLeaseId.New(), $"slot-{slot.Id.Value}", 25_000, Before));

        var hall = Assert.Single((await October()).Halls);

        Assert.Equal((string.Empty, TimeSpan.FromHours(1), 1, 4, 25_000L), (hall.Name, hall.Rented, hall.Classes, hall.People, hall.SumKopecks));
    }

    [Fact]
    public async Task AMonthWithoutRental_IsEmpty_AndNoMonth_MeansTheOneThatRunsNow()
    {
        Rental(_bright, Oct(5, 15), 1, 30_000);

        var august = await Client().GetAsync(Landlord, 2026, 8, CancellationToken.None);
        var now = await Client().GetAsync(Landlord, null, null, CancellationToken.None);

        Assert.Empty(august.Halls);
        Assert.False(august.IsCurrent);
        Assert.Equal((2026, 10, true, 30_000L), (now.Year, now.Month, now.IsCurrent, now.SumKopecks));
    }

    [Fact]
    public async Task AnotherSpace_SeesNothingOfIt()
    {
        Rental(_bright, Oct(5, 15), 1, 30_000);

        Assert.Empty((await Client().GetAsync(TenantId.New(), 2026, 10, CancellationToken.None)).Halls);
    }
}
