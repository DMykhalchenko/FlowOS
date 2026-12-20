// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #8129 — one ClassTermsChanged per EDIT, naming which of time / place / price moved, so the people booked into a class are told once however many aggregate
// calls the edit took. The cases that must stay silent matter as much as the ones that fire: a title fix must not tell anyone anything.
public sealed class ClassTermsChangedTests
{
    private static readonly HallId Hall = HallId.New();
    private static readonly HallId OtherHall = HallId.New();
    // ScheduleSlot.Create compares the start with the real clock, so a near date goes stale and the whole class fails (#8403).
    private static readonly DateTimeOffset Now = new(2099, 10, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange Range = new(Now.AddDays(3), Now.AddDays(3).AddHours(1));

    private static ScheduleSlot Published(long? price = 30000)
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", Range, 10, "Hatha", Hall, priceKopecks: price, hallCapacity: 20);
        slot.OpenBooking(silent: true, nowUtc: Now);
        slot.ClearDomainEvents();
        return slot;
    }

    private static void Details(ScheduleSlot slot, string title = "Morning Yoga", HallId? hall = null, int capacity = 10, long? price = 30000) =>
        slot.UpdateDetails(title, "Hatha", hall ?? Hall, capacity, price, hallCapacity: 20);

    private static ClassTermsChanged[] Raised(ScheduleSlot slot) => [.. slot.DomainEvents.OfType<ClassTermsChanged>()];

    [Fact]
    public void ATimeOnlyEdit_RaisesOneEvent_Time()
    {
        var slot = Published();

        slot.UpdateTimeRange(new TimeRange(Range.StartUtc.AddHours(2), Range.EndUtc.AddHours(2)), Now);
        slot.ConcludeEdit(Now);

        var e = Assert.Single(Raised(slot));
        Assert.Equal(ClassTermsChange.Time, e.Changed);
        Assert.Equal(Range.StartUtc, e.PreviousStartUtc);
        Assert.Equal(Range.StartUtc.AddHours(2), e.StartUtc);
    }

    [Fact]
    public void AHallOnlyEdit_RaisesOneEvent_Place()
    {
        var slot = Published();

        Details(slot, hall: OtherHall);
        slot.ConcludeEdit(Now);

        var e = Assert.Single(Raised(slot));
        Assert.Equal(ClassTermsChange.Place, e.Changed);
        Assert.Equal(Hall, e.PreviousHallId);
        Assert.Equal(OtherHall, e.HallId);
    }

    [Fact]
    public void APriceOnlyEdit_RaisesOneEvent_Price_WithTheOldAndTheNewPrice()
    {
        var slot = Published(price: 30000);

        Details(slot, price: 50000);
        slot.ConcludeEdit(Now);

        var e = Assert.Single(Raised(slot));
        Assert.Equal(ClassTermsChange.Price, e.Changed);
        Assert.Equal(30000, e.PreviousPriceKopecks);
        Assert.Equal(50000, e.PriceKopecks);
    }

    [Fact]
    public void ATimeAndPriceEdit_IsOneEvent_NotTwo_EvenThoughTwoAggregateCallsRan()
    {
        var slot = Published(price: 30000);

        slot.UpdateTimeRange(new TimeRange(Range.StartUtc.AddHours(1), Range.EndUtc.AddHours(1)), Now);
        Details(slot, price: 50000);
        slot.ConcludeEdit(Now);

        // the positive half: the underlying ScheduleUpdated DID fire twice, which is exactly why this event exists
        Assert.Equal(2, slot.DomainEvents.OfType<ScheduleUpdated>().Count());
        var e = Assert.Single(Raised(slot));
        Assert.Equal(ClassTermsChange.Time | ClassTermsChange.Price, e.Changed);
    }

    [Fact]
    public void ADetailsCallThatRunsFirst_DoesNotHideATimeChangeThatFollows()
    {
        var slot = Published();

        Details(slot, title: "Renamed");
        slot.UpdateTimeRange(new TimeRange(Range.StartUtc.AddHours(1), Range.EndUtc.AddHours(1)), Now);
        slot.ConcludeEdit(Now);

        Assert.Equal(ClassTermsChange.Time, Assert.Single(Raised(slot)).Changed);
    }

    [Fact]
    public void ATitleCapacityOrDescriptionEdit_RaisesNothing()
    {
        var slot = Published();

        Details(slot, title: "Renamed", capacity: 12);
        slot.ConcludeEdit(Now);

        Assert.NotEmpty(slot.DomainEvents.OfType<ScheduleUpdated>());   // positive half: the edit DID happen and ScheduleUpdated fired
        Assert.Empty(Raised(slot));
    }

    [Fact]
    public void AnUnchangedResubmission_RaisesNothing()
    {
        var slot = Published();

        slot.UpdateTimeRange(Range, Now);
        Details(slot);
        slot.ConcludeEdit(Now);

        Assert.Empty(Raised(slot));
    }

    [Fact]
    public void ADraft_RaisesNothing_NobodyIsBookedIntoIt()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Draft", Range, 10, "Hatha", Hall, priceKopecks: 30000, hallCapacity: 20);   // a draft until OpenBooking
        slot.ClearDomainEvents();

        slot.UpdateTimeRange(new TimeRange(Range.StartUtc.AddHours(1), Range.EndUtc.AddHours(1)), Now);
        slot.ConcludeEdit(Now);

        Assert.Empty(Raised(slot));
    }

    [Fact]
    public void ACancelledClass_RaisesNothing()
    {
        var slot = Published();
        slot.Cancel("host_cancelled", Now);
        slot.ClearDomainEvents();

        slot.ConcludeEdit(Now);

        Assert.Empty(Raised(slot));
    }

    [Fact]
    public void AClassThatHasBegun_RaisesNothing_ItsPriceCanStillBeCorrected()
    {
        var slot = Published(price: 30000);
        var duringTheClass = Range.StartUtc.AddMinutes(10);

        Details(slot, price: 50000);
        slot.ConcludeEdit(duringTheClass);

        Assert.Empty(Raised(slot));
    }

    [Fact]
    public void TwoConcludeCallsInARow_GiveOneEvent()
    {
        var slot = Published();

        Details(slot, price: 50000);
        slot.ConcludeEdit(Now);
        slot.ConcludeEdit(Now);

        Assert.Single(Raised(slot));
    }

    [Fact]
    public void TwoSeparateEdits_GetTwoDifferentChangeIds_AndTheSecondComparesAgainstTheFirstResult()
    {
        var slot = Published(price: 30000);

        Details(slot, price: 50000);
        slot.ConcludeEdit(Now);
        Details(slot, price: 70000);
        slot.ConcludeEdit(Now);

        var events = Raised(slot);
        Assert.Equal(2, events.Length);
        Assert.NotEqual(events[0].ChangeId, events[1].ChangeId);
        Assert.Equal(50000, events[1].PreviousPriceKopecks);   // not 30000: the baseline was dropped after the first edit
    }

    [Fact]
    public void MoveOnline_RaisesNoTermsChange_ClassMovedOnlineOwnsThatNotice()
    {
        var slot = Published();

        slot.MoveOnline("https://zoom.us/j/123456789", Now);
        slot.ConcludeEdit(Now);

        Assert.Empty(Raised(slot));
    }

    [Fact]
    public void AVenuelessClass_CarriesANullTenantOnTheEvent()
    {
        var slot = ScheduleSlot.Create(null, "Online", Range, 10, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), priceKopecks: 30000);
        slot.OpenBooking(silent: true, nowUtc: Now);
        slot.ClearDomainEvents();

        slot.UpdateDetails("Online", "Hatha", null, 10, 50000, hallCapacity: null);
        slot.ConcludeEdit(Now);

        Assert.Null(Assert.Single(Raised(slot)).TenantId);
    }

    // #12684 — a class with no hall is held at its address.
    private static ScheduleSlot AtAddress()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", Range, 10, "Hatha", null, location: "Old street 1", priceKopecks: 30000);
        slot.OpenBooking(silent: true, nowUtc: Now);
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void ANewAddress_RaisesOneEvent_Place_WithBothAddresses()
    {
        var slot = AtAddress();

        slot.ChangeAddress(" New street 2 ", Now);
        slot.ConcludeEdit(Now);

        var e = Assert.Single(Raised(slot));
        Assert.Equal(ClassTermsChange.Place, e.Changed);
        Assert.Equal("Old street 1", e.PreviousLocation);
        Assert.Equal("New street 2", e.Location);
        Assert.Equal("New street 2", slot.Location);
    }

    [Fact]
    public void TheSameAddressAgain_RaisesNothing()
    {
        var slot = AtAddress();

        slot.ChangeAddress("Old street 1", Now);
        slot.ConcludeEdit(Now);

        Assert.Empty(slot.DomainEvents);
    }

    [Fact]
    public void AClassInAHall_TakesNoAddress()
    {
        var slot = Published();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ChangeAddress("New street 2", Now));

        Assert.Equal("schedule.slot_has_a_venue", ex.Message);
        Assert.NotEqual("New street 2", slot.Location);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AnAddressCannotBeCleared(string blank)
    {
        var slot = AtAddress();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.ChangeAddress(blank, Now));

        Assert.Equal("schedule.place_required", ex.Message);
        Assert.Equal("Old street 1", slot.Location);
    }
}
