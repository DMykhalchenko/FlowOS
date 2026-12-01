// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #11695 — a practitioner's draft remembers the rented hall it is meant for without being placed in it.
public sealed class ScheduleSlotPlanLeasedHallTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly DateTimeOffset Start = new(2099, 5, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlannedLeasedHall Place = new(TenantId.New(), HallId.New());

    private static ScheduleSlot VenuelessDraft(ClassFormat format = ClassFormat.InPerson) =>
        ScheduleSlot.CreateDraft(
            null, "Pop-up", SlotOwner.Practitioner(Teacher), new TimeRange(Start, Start.AddHours(1)), 8, "Hatha",
            format: format, meetingLink: format == ClassFormat.Online ? "https://zoom.us/j/123456789" : null);

    [Fact]
    public void ThePlan_IsRemembered_AndTheDraftIsNotPlaced()
    {
        var draft = VenuelessDraft();

        draft.PlanLeasedHall(Place);

        Assert.Equal(Place, draft.PlannedLeasedHall);
        Assert.Null(draft.TenantId);
        Assert.Null(draft.HallId);
    }

    [Fact]
    public void PlacingTheDraft_ForgetsThePlan()
    {
        var draft = VenuelessDraft();
        draft.PlanLeasedHall(Place);

        draft.PlaceInLeasedHall(Place.Studio, Place.Hall);

        Assert.Null(draft.PlannedLeasedHall);
        Assert.Equal(Place.Hall, draft.HallId);
    }

    [Fact]
    public void AnAddressGivenInstead_ForgetsThePlan()
    {
        var draft = VenuelessDraft();
        draft.PlanLeasedHall(Place);

        draft.SetPlace("вул. Інша, 2", null, Start.AddDays(-1));

        Assert.Null(draft.PlannedLeasedHall);
        Assert.Equal("вул. Інша, 2", draft.Location);
    }

    // A class that went online has no hall to take: a plan left behind would refuse its opening.
    [Fact]
    public void ADraftMovedOnline_ForgetsThePlan_AndStillOpens()
    {
        var draft = VenuelessDraft();
        draft.PlanLeasedHall(Place);

        draft.MoveOnline("https://zoom.us/j/123456789", Start.AddDays(-1));
        draft.OpenBooking(nowUtc: Start.AddDays(-1));

        Assert.Null(draft.PlannedLeasedHall);
        Assert.Equal(ScheduleSlotStatus.BookingOpen, draft.Status);
    }

    [Fact]
    public void AnOnlineDraft_AStudiosDraft_AndAnOpenedClass_PlanNoHall()
    {
        var studios = ScheduleSlot.CreateDraft(TenantId.New(), "Клас", timeRange: new TimeRange(Start, Start.AddHours(1)), capacity: 8, discipline: "Hatha");
        var opened = ScheduleSlot.Create(
            null, "Pop-up", new TimeRange(Start, Start.AddHours(1)), 8, "Hatha", null, location: "Pop-up place", ownedBy: SlotOwner.Practitioner(Teacher));

        Assert.Equal("schedule.online_class_has_no_venue", Assert.Throws<InvalidOperationException>(() => VenuelessDraft(ClassFormat.Online).PlanLeasedHall(Place)).Message);
        Assert.Equal("schedule.draft_owner_not_practitioner", Assert.Throws<InvalidOperationException>(() => studios.PlanLeasedHall(Place)).Message);
        Assert.Equal("schedule.slot_not_a_draft", Assert.Throws<InvalidOperationException>(() => opened.PlanLeasedHall(Place)).Message);
    }

    [Fact]
    public void APlacedDraft_PlansNoOtherHall()
    {
        var draft = VenuelessDraft();
        draft.PlaceInLeasedHall(Place.Studio, Place.Hall);

        var ex = Assert.Throws<InvalidOperationException>(() => draft.PlanLeasedHall(new PlannedLeasedHall(Place.Studio, HallId.New())));

        Assert.Equal("schedule.draft_already_placed", ex.Message);
    }
}
