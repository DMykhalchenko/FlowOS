// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Places;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7680 layer 2 (board EventRentOwner, D52-X85) — what the owner of a hall is told about the renter's class besides the count: who rents, the rent and whether it is
// posted as paid, the shelter. The class holds no link to its rental, so the rental is found by the studio's hall, the renter and a confirmed window that holds the class.
public sealed class RentedClassFactsReaderTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly Guid Hall = Guid.NewGuid();
    private static readonly DateTimeOffset Anchor = new(2100, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Anchor.AddDays(10).AddHours(10);

    private sealed class Fixture
    {
        public required IServiceProvider Services { get; init; }
        public required ScheduleSlot Slot { get; init; }
        public required PlatformActorId Renter { get; init; }
        public required IRentChargeRepository Charges { get; init; }
        public required HallRentalRequest Request { get; init; }
    }

    private static Fixture Setup(
        long priceKopecks = 40000, RentChargeStatus? charge = RentChargeStatus.Settled, bool otherRenter = false, bool windowMissesClass = false,
        PlaceAmenity? shelter = null, bool slotWithoutHall = false)
    {
        var renter = PlatformActorId.New();
        var slot = ScheduleSlot.Create(
            Studio, "Віньяса", new TimeRange(ClassStart, ClassStart.AddHours(1)), 12, "yoga",
            hallId: slotWithoutHall ? null : new HallId(Hall), ownedBy: SlotOwner.Practitioner(renter));

        var windowStart = windowMissesClass ? ClassStart.AddDays(1) : ClassStart;
        var request = HallRentalRequest.Request(
            Studio, otherRenter ? PlatformActorId.New() : renter, Hall, windowStart, windowStart.AddHours(1), freeCancelHours: 24, now: Anchor);
        request.Confirm(priceKopecks, HostLeaseId.New(), Anchor);

        var requests = Substitute.For<IHallRentalRequestRepository>();
        requests.ListForLandlordAsync(Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<HallRentalRequest>>([request]));

        var charges = Substitute.For<IRentChargeRepository>();
        if (charge is { } status)
        {
            var posted = RentCharge.RecordForRental(Studio, RentPayer.Practitioner(renter), HostLeaseId.New(), request.Id.Value, priceKopecks, Anchor);
            if (status == RentChargeStatus.Settled)
                posted.Settle(Anchor);
            else if (status == RentChargeStatus.Waived)
                posted.Waive("free_for", Anchor);
            charges.FindByOccurrenceAsync(Studio, RentCharge.RentalOccurrenceRef(request.Id.Value), Arg.Any<CancellationToken>()).Returns(Task.FromResult<RentCharge?>(posted));
        }

        var profiles = Substitute.For<IPractitionerProfileRepository>();
        profiles.FindByActorAsync(renter, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PractitionerProfile?>(PractitionerProfile.Create(renter, "Марія Бондар")));

        var places = Substitute.For<IPlaceCharacteristicsRepository>();
        var characteristics = PlaceCharacteristics.Create(Studio);
        if (shelter is not null)
            characteristics.SetAmenities([shelter], [], "test", Anchor);
        places.FindAsync(Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<PlaceCharacteristics?>(characteristics));

        var services = new ServiceCollection()
            .AddSingleton(requests).AddSingleton(charges).AddSingleton(profiles).AddSingleton(places)
            .BuildServiceProvider();
        return new Fixture { Services = services, Slot = slot, Renter = renter, Charges = charges, Request = request };
    }

    private static Task<RentedClassFacts?> Read(Fixture f) => RentedClassFactsReader.ReadAsync(f.Services, f.Slot, Studio, CancellationToken.None);

    [Fact]
    public async Task ARentalWhoseChargeIsSettled_ReadsPaid_WithTheRenterAndTheHours()
    {
        var facts = await Read(Setup());

        Assert.NotNull(facts);
        Assert.Equal("Марія Бондар", facts.RenterName);
        Assert.Equal(40000, facts.RentKopecks);
        Assert.True(facts.RentPaid);
        Assert.Equal(60, facts.DurationMinutes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(RentChargeStatus.Due)]
    public async Task ARentalNotPostedAsPaid_ReadsDue(RentChargeStatus? charge)
    {
        var facts = await Read(Setup(charge: charge));

        Assert.NotNull(facts);
        Assert.Equal(40000, facts.RentKopecks);
        Assert.False(facts.RentPaid);
    }

    [Fact]
    public async Task AForgivenCharge_DrawsNoRentLine()
    {
        var facts = await Read(Setup(charge: RentChargeStatus.Waived));

        Assert.NotNull(facts);
        Assert.Null(facts.RentKopecks);
    }

    [Fact]
    public async Task AFreeWindow_DrawsNoRentLine()
    {
        var facts = await Read(Setup(priceKopecks: 0, charge: null));

        Assert.NotNull(facts);
        Assert.Null(facts.RentKopecks);
    }

    // #7680 layer 3 — «Скасувати оренду» names no rental on the page: the facts carry the one the class sits in, found by hall, renter and window, and none when no confirmed one holds it.
    [Fact]
    public async Task TheFacts_CarryTheRequestOfTheRentalThatHoldsTheClass_AndNoneForAnotherTeacherOrWindow()
    {
        var mine = Setup();
        var another = await Read(Setup(otherRenter: true));
        var elsewhere = await Read(Setup(windowMissesClass: true));

        Assert.Equal(mine.Request.Id.Value, (await Read(mine))?.RequestId);
        Assert.NotNull(another);
        Assert.Null(another.RequestId);
        Assert.NotNull(elsewhere);
        Assert.Null(elsewhere.RequestId);
    }

    [Fact]
    public async Task ARentalOfAnotherTeacher_OrOfAnotherWindow_IsNotThisClassesRent()
    {
        var another = await Read(Setup(otherRenter: true));
        var elsewhere = await Read(Setup(windowMissesClass: true));

        Assert.Null(another?.RentKopecks);
        Assert.Null(elsewhere?.RentKopecks);
    }

    [Fact]
    public async Task TheShelterComesFromTheSpacesOwnAmenity_AndNoAmenityMeansNoLine()
    {
        var withShelter = await Read(Setup(shelter: PlaceAmenity.Shelter(PlaceAmenity.ShelterKey, "підвал", 3, ShelterAlarmOutcome.Cancel)));
        var without = await Read(Setup());

        Assert.NotNull(withShelter);
        Assert.True(withShelter.HasShelter);
        Assert.Equal(3, withShelter.ShelterMinutes);
        Assert.Equal(ShelterAlarmOutcome.Cancel, withShelter.AlarmRule);
        Assert.NotNull(without);
        Assert.False(without.HasShelter);
    }

    [Fact]
    public async Task AClassWithNoHall_HasNoRentalFacts()
    {
        Assert.Null(await Read(Setup(slotWithoutHall: true)));
    }
}
