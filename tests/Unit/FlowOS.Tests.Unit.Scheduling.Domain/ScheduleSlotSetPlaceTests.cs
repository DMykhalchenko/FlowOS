using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// INV-SCH-020 (#8950, layer 2) — giving a class with no studio its place after it exists.
public sealed class ScheduleSlotSetPlaceTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";

    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Today = new(2099, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange Range = new(Today.AddDays(5), Today.AddDays(5).AddHours(1));

    private static ScheduleSlot Draft() =>
        ScheduleSlot.CreateDraft(null, "Pop-up", SlotOwner.Practitioner(Teacher), Range, 8, "Hatha");

    private static ScheduleSlot OpenClass()
    {
        var slot = ScheduleSlot.Create(null, "Street Yoga", Range, 10, "Hatha", null, location: "Park", ownedBy: SlotOwner.Practitioner(Teacher));
        slot.OpenBooking();
        slot.ClearDomainEvents();
        return slot;
    }

    [Fact]
    public void ADraftWithNoPlace_TakesOne_AndThenOpens()
    {
        var draft = Draft();

        draft.SetPlace("Park Shevchenko, by the fountain", null, Today);
        draft.OpenBooking(nowUtc: Today);

        Assert.Equal("Park Shevchenko, by the fountain", draft.Location);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
    }

    [Fact]
    public void ADraft_RaisesNothing_ItIsNotYetAClassTheCalendarKnows()
    {
        var draft = Draft();

        draft.SetPlace("Park", null, Today);

        Assert.Empty(draft.DomainEvents.OfType<ScheduleUpdated>());
    }

    [Fact]
    public void AnOpenClass_ChangesItsPlace_AndTheCalendarIsTold()
    {
        var slot = OpenClass();

        slot.SetPlace("  Hydropark, the north beach  ", null, Today);

        Assert.Equal("Hydropark, the north beach", slot.Location);
        Assert.Equal("Hydropark, the north beach", Assert.Single(slot.DomainEvents.OfType<ScheduleUpdated>()).Location);
        Assert.Equal(SlotOwner.Practitioner(Teacher), slot.Owner);
        Assert.Null(slot.TenantId);
    }

    [Fact]
    public void APointOnTheMapAlone_IsAPlace()
    {
        var draft = Draft();
        var point = GeoCoordinates.Create(50.45, 30.52);

        draft.SetPlace(null, point, Today);

        Assert.Equal(point, draft.GeoLocation);
        Assert.Null(draft.Location);
    }

    [Fact]
    public void TheSamePlaceAgain_IsANoOp_SoARetryIsSafe()
    {
        var slot = OpenClass();

        slot.SetPlace("Park", null, Today);

        Assert.Empty(slot.DomainEvents);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ThePlaceCannotBeCleared(string? blank)
    {
        var slot = OpenClass();

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetPlace(blank, null, Today));

        Assert.Equal("schedule.place_required", ex.Message);
        Assert.Equal("Park", slot.Location);
    }

    [Fact]
    public void AnOnlineClass_HasNoVenue()
    {
        var online = ScheduleSlot.Create(
            null, "Zoom", Range, 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(Teacher), format: ClassFormat.Online, meetingLink: Room);

        var ex = Assert.Throws<InvalidOperationException>(() => online.SetPlace("Park", null, Today));

        Assert.Equal("schedule.online_class_has_no_venue", ex.Message);
    }

    [Fact]
    public void AStudiosClass_TakesItsVenueFromTheStudio()
    {
        var studios = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", Range, 10, "Hatha", null);

        var ex = Assert.Throws<InvalidOperationException>(() => studios.SetPlace("Park", null, Today));

        Assert.Equal("schedule.slot_has_a_venue", ex.Message);
    }

    [Fact]
    public void ADraftTakenIntoALeasedHall_IsTheStudiosVenueNow()
    {
        var draft = Draft();
        draft.PlaceInLeasedHall(TenantId.New(), HallId.New());

        var ex = Assert.Throws<InvalidOperationException>(() => draft.SetPlace("Park", null, Today));

        Assert.Equal("schedule.slot_has_a_venue", ex.Message);
    }

    [Fact]
    public void ACancelledClass_IsRefused()
    {
        var slot = OpenClass();
        slot.Cancel("host_cancelled", Today);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.SetPlace("Hydropark", null, Today));

        Assert.Equal("schedule.class_cancelled", ex.Message);
    }

    [Fact]
    public void AnOpenClass_RaisesClassPlaceSet_AndADraftDoesNot()
    {
        var open = OpenClass();
        var draft = Draft();

        open.SetPlace("Hydropark", null, Today);
        draft.SetPlace("Hydropark", null, Today);

        Assert.Equal(open.Id, Assert.Single(open.DomainEvents.OfType<ClassPlaceSet>()).SlotId);
        Assert.Empty(draft.DomainEvents.OfType<ClassPlaceSet>());
    }

    [Fact]
    public void AClassWithNoStudioAndNoPlace_HasNoAlarm_UntilItHasOne()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            null, "Street Yoga", Range, 10, "Hatha", null, ownedBy: SlotOwner.Practitioner(Teacher));
        slot.OpenBooking(nowUtc: Today);
        var during = Range.StartUtc.AddMinutes(10);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.EnterAlarm(during));
        slot.SetPlace("Park", null, during);
        slot.EnterAlarm(during);

        Assert.Equal("schedule.alarm_requires_place", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Alarm, slot.Status);
    }

    [Fact]
    public void EditingTheDetails_CannotClearThePlace()
    {
        var slot = OpenClass();

        slot.UpdateDetails("Street Yoga — Winter", "Hatha", hallId: null, capacity: 12, priceKopecks: 20000, hallCapacity: null);

        Assert.Equal("Park", slot.Location);
    }
}
