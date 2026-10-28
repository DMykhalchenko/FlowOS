using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// INV-SCH-020 (#8950, owner 2026-10-28) — an in-person class with no studio names its place.
public sealed class ScheduleSlotPlaceRequiredTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";

    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Today = new(2099, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeRange Range = new(Today.AddDays(5), Today.AddDays(5).AddHours(1));

    private static ScheduleSlot Create(string? location = null, GeoCoordinates? geo = null, ClassFormat format = ClassFormat.InPerson, string? link = null) =>
        ScheduleSlot.Create(
            null, "Street Yoga", Range, 10, "Hatha", null, location: location, geoLocation: geo,
            ownedBy: SlotOwner.Practitioner(Teacher), format: format, meetingLink: link);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnInPersonClassWithNoStudio_AndNoPlace_IsRefused(string? address)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Create(address));

        Assert.Equal("schedule.place_required", ex.Message);
    }

    [Fact]
    public void AnAddress_IsAPlace()
    {
        var slot = Create(location: "Park Shevchenko, by the fountain");

        Assert.Equal("Park Shevchenko, by the fountain", slot.Location);
    }

    [Fact]
    public void APointOnTheMap_IsAPlace()
    {
        var slot = Create(geo: GeoCoordinates.Create(50.45, 30.52));

        Assert.NotNull(slot.GeoLocation);
    }

    [Fact]
    public void AnOnlineClassWithNoStudio_NeedsNoPlace()
    {
        var slot = Create(format: ClassFormat.Online, link: Room);

        Assert.Null(slot.Location);
    }

    [Fact]
    public void AHybridClassWithNoPlace_KeepsItsOwnKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Create(format: ClassFormat.Hybrid, link: Room));

        Assert.Equal("schedule.hybrid_class_requires_place", ex.Message);
    }

    [Fact]
    public void AStudiosClass_NeedsNoAddress_TheStudioIsTheVenue()
    {
        var slot = ScheduleSlot.Create(TenantId.New(), "Morning Yoga", Range, 10, "Hatha", null);

        Assert.Null(slot.Location);
    }

    [Fact]
    public void AHistoricalFixture_IsExempt_ItPredatesTheRule()
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(
            null, "Conducted", new TimeRange(Today.AddDays(-3), Today.AddDays(-3).AddHours(1)), 8, "Hatha", null,
            ownedBy: SlotOwner.Practitioner(Teacher));

        Assert.Null(slot.Location);
    }

    [Fact]
    public void ADraftIsBornWithoutAPlace_AndCannotBeOpenedWithout()
    {
        var draft = ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(Teacher), Range, 8, "Hatha");

        var ex = Assert.Throws<InvalidOperationException>(() => draft.OpenBooking(nowUtc: Today));

        Assert.Equal("schedule.place_required", ex.Message);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
    }

    [Fact]
    public void AnOnlineDraft_OpensWithNoPlace()
    {
        var draft = ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(Teacher), Range, 8, "Hatha", format: ClassFormat.Online, meetingLink: Room);

        draft.OpenBooking(nowUtc: Today);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
    }

    [Fact]
    public void ADraftTakenIntoALeasedHall_OpensWithNoAddress()
    {
        var draft = ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(Teacher), Range, 8, "Hatha");
        draft.PlaceInLeasedHall(TenantId.New(), HallId.New());

        draft.OpenBooking(nowUtc: Today);

        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
    }
}
