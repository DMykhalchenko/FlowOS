// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7384 / DEC-236 item 3 — INV-SCH-011's one narrow exception: an in-person class moves online as a part of cancelling its hall rental.
public sealed class ScheduleSlotMoveOnlineTests
{
    private const string Room = "https://zoom.us/j/123456789?room=main";
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(3);

    private static ScheduleSlot InPerson(TenantId tenant, SlotOwner? owner = null, string? location = "Камерний зал") =>
        ScheduleSlot.Create(
            tenant, "Хатха", new TimeRange(Start, Start.AddHours(1)), 10, "yoga", HallId.New(), ownedBy: owner, location: location,
            geoLocation: null);

    [Fact]
    public void AnInPersonClass_BecomesOnline_WithoutAVenue_AndKeepsItsOwner()
    {
        var tenant = TenantId.New();
        var teacher = PlatformActorId.New();
        var slot = InPerson(tenant, SlotOwner.Practitioner(teacher));
        slot.ClearDomainEvents();
        var sequence = slot.Sequence;

        var movedAt = DateTimeOffset.UtcNow;
        slot.MoveOnline(Room, movedAt);

        Assert.Equal(ClassFormat.Online, slot.Format);
        Assert.Equal(movedAt, slot.MovedOnlineAtUtc);
        Assert.Null(slot.HallId);
        Assert.Null(slot.GeoLocation);
        Assert.Equal("Online", slot.Location);
        Assert.Equal(Room, slot.MeetingLink!.Value.Value);
        Assert.Equal(tenant, slot.TenantId);
        Assert.Equal(SlotOwner.Practitioner(teacher), slot.Owner);
        Assert.True(slot.Sequence > sequence);
    }

    [Fact]
    public void TheEventSaysOnline_AndCarriesNoLink()
    {
        var slot = InPerson(TenantId.New());
        slot.ClearDomainEvents();

        slot.MoveOnline(Room, DateTimeOffset.UtcNow);

        var updated = Assert.Single(slot.DomainEvents.OfType<ScheduleUpdated>());
        Assert.Equal(ClassFormat.Online, updated.Format);
        Assert.Equal("Online", updated.Location);
        Assert.DoesNotContain(Room, updated.ToString());
        Assert.Empty(slot.DomainEvents.OfType<SlotMeetingLinkChanged>());
    }

    // #7902 — the fact the people booked need told: ScheduleUpdated reaches no person. Raised once per move, with no link.
    [Fact]
    public void AMove_RaisesClassMovedOnlineOnce_NamingTheSlotAndTheMoment_AndNoLink()
    {
        var tenant = TenantId.New();
        var slot = InPerson(tenant);
        slot.ClearDomainEvents();
        var now = DateTimeOffset.UtcNow;

        slot.MoveOnline(Room, now);

        var moved = Assert.Single(slot.DomainEvents.OfType<ClassMovedOnline>());
        Assert.Equal((tenant, slot.Id, now), (moved.TenantId, moved.SlotId, moved.MovedOnlineAtUtc));
        Assert.DoesNotContain(Room, moved.ToString());
    }

    // A draft nobody can be booked into has nobody to tell (and, like ScheduleUpdated, is announced by the creation when it opens).
    [Fact]
    public void ADraftThatIsStillBeingCreated_RaisesNoClassMovedOnline()
    {
        var slot = ScheduleSlot.CreateDraft(
            TenantId.New(), "Хатха", timeRange: new TimeRange(Start, Start.AddHours(1)), capacity: 10, discipline: "yoga", hallId: HallId.New());
        slot.ClearDomainEvents();

        slot.MoveOnline(Room, DateTimeOffset.UtcNow);

        Assert.Empty(slot.DomainEvents.OfType<ClassMovedOnline>());
    }

    [Fact]
    public void ARepeatWithTheSameLink_IsANoOp_AndRaisesNothing()
    {
        var slot = InPerson(TenantId.New());
        slot.MoveOnline(Room, DateTimeOffset.UtcNow);
        slot.ClearDomainEvents();
        var sequence = slot.Sequence;

        slot.MoveOnline(Room, DateTimeOffset.UtcNow);

        Assert.Empty(slot.DomainEvents);
        Assert.Equal(sequence, slot.Sequence);
    }

    [Fact]
    public void AClassAlreadyOnlineWithAnotherLink_IsRefused_ItIsNotAGeneralFormatChange()
    {
        var slot = InPerson(TenantId.New());
        slot.MoveOnline(Room, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => slot.MoveOnline("https://zoom.us/j/987654321", DateTimeOffset.UtcNow));

        Assert.Equal("schedule.class_already_online", ex.Message);
    }

    [Fact]
    public void ACancelledClass_AndAClassThatHasStarted_AreRefused_AndNothingChanges()
    {
        var cancelled = InPerson(TenantId.New());
        cancelled.Cancel("hall_closed", DateTimeOffset.UtcNow);
        var started = InPerson(TenantId.New());

        var onCancelled = Assert.Throws<InvalidOperationException>(() => cancelled.MoveOnline(Room, DateTimeOffset.UtcNow));
        var onStarted = Assert.Throws<InvalidOperationException>(() => started.MoveOnline(Room, Start.AddMinutes(1)));

        Assert.Equal("schedule.class_cancelled", onCancelled.Message);
        Assert.Equal("schedule.slot_already_started", onStarted.Message);
        Assert.Equal(ClassFormat.InPerson, started.Format);
        Assert.NotNull(started.HallId);
        Assert.Null(started.MeetingLink);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a link")]
    public void ABadLink_IsRefused_AndTheClassKeepsItsHall(string? link)
    {
        var slot = InPerson(TenantId.New());

        Assert.Throws<InvalidOperationException>(() => slot.MoveOnline(link, DateTimeOffset.UtcNow));

        Assert.Equal(ClassFormat.InPerson, slot.Format);
        Assert.NotNull(slot.HallId);
    }
}
