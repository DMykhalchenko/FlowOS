// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7904 / DEC-362 B-5 — a practitioner who rents a studio's hall owns the class; the draft takes the studio as its venue WITHOUT the owner changing.
public sealed class ScheduleSlotPlaceInLeasedHallTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(5);

    private static ScheduleSlot VenuelessDraft(ClassFormat format = ClassFormat.InPerson) =>
        ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(Teacher), new TimeRange(Start, Start.AddHours(1)), 8, "Hatha",
            format: format, meetingLink: format == ClassFormat.Online ? "https://zoom.us/j/123456789" : null);

    [Fact]
    public void ThePractitionersDraft_TakesTheStudioAsItsVenue_AndKeepsItsOwner()
    {
        var studio = TenantId.New();
        var hall = HallId.New();
        var draft = VenuelessDraft();

        draft.PlaceInLeasedHall(studio, hall);

        Assert.Equal(studio, draft.TenantId);
        Assert.Equal(hall, draft.HallId);
        Assert.Equal(SlotOwner.Practitioner(Teacher), draft.Owner);
        Assert.NotEqual(SlotOwner.Studio(studio), draft.Owner);
        Assert.Equal(ScheduleSlotStatus.Draft, draft.Status);
    }

    [Fact]
    public void ThePlacement_IsStillThePractitionersWhenTheClassIsOpened()
    {
        var studio = TenantId.New();
        var draft = VenuelessDraft();
        draft.PlaceInLeasedHall(studio, HallId.New());

        draft.OpenBooking(hallCapacity: 20, location: "Камерний зал");

        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
        Assert.Equal(SlotOwner.Practitioner(Teacher), draft.Owner);
        Assert.Equal(studio, draft.TenantId);
    }

    [Fact]
    public void TheSamePlacementAgain_IsANoOp_AnotherOneIsRefused()
    {
        var studio = TenantId.New();
        var hall = HallId.New();
        var draft = VenuelessDraft();
        draft.PlaceInLeasedHall(studio, hall);
        var sequence = draft.Sequence;

        draft.PlaceInLeasedHall(studio, hall);
        var ex = Assert.Throws<InvalidOperationException>(() => draft.PlaceInLeasedHall(studio, HallId.New()));

        Assert.Equal(sequence, draft.Sequence);
        Assert.Equal("schedule.draft_already_placed", ex.Message);
        Assert.Equal(hall, draft.HallId);
    }

    [Fact]
    public void AStudiosOwnDraft_IsRefused_ItHasItsOwnPlaceByOtherMeans()
    {
        var studio = TenantId.New();
        var draft = ScheduleSlot.CreateDraft(studio, "Клас", timeRange: new TimeRange(Start, Start.AddHours(1)), capacity: 8, discipline: "Hatha");

        var ex = Assert.Throws<InvalidOperationException>(() => draft.PlaceInLeasedHall(studio, HallId.New()));

        Assert.Equal("schedule.draft_owner_not_practitioner", ex.Message);
        Assert.Null(draft.HallId);
    }

    [Fact]
    public void AnOnlineDraft_AndAnOpenedClass_AreRefused()
    {
        var online = VenuelessDraft(ClassFormat.Online);
        var opened = ScheduleSlot.Create(
            null, "Pop-up", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", null,
            location: "Pop-up place", ownedBy: SlotOwner.Practitioner(Teacher));

        var onlineEx = Assert.Throws<InvalidOperationException>(() => online.PlaceInLeasedHall(TenantId.New(), HallId.New()));
        var openedEx = Assert.Throws<InvalidOperationException>(() => opened.PlaceInLeasedHall(TenantId.New(), HallId.New()));

        Assert.Equal("schedule.online_class_has_no_venue", onlineEx.Message);
        Assert.Equal("schedule.slot_not_a_draft", openedEx.Message);
    }
}
