// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-255 D21-S1 / #10431 — a person tells the space she cannot come: she must be the linked instructor of THIS studio who leads the class.
public sealed class ReportLeaderCannotComeHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly PlatformActorId _leaderActor = PlatformActorId.New();
    private readonly FakeScheduleSlotRepository _slots = new();
    private readonly FakeStudioInstructorRepository _instructors = new();
    private readonly FixedTimeProvider _clock = new(Now);
    private readonly StudioInstructor _leader;

    public ReportLeaderCannotComeHandlerTests()
    {
        _leader = StudioInstructor.Create(_tenant, "Марія Бондар");
        _leader.LinkActor(_leaderActor);
        _instructors.AddAsync(_leader, CancellationToken.None).GetAwaiter().GetResult();
    }

    private ScheduleSlot OpenClass(StudioInstructorId? leader)
    {
        var slot = ScheduleSlot.Create(_tenant, "Практика", new TimeRange(Start, Start.AddMinutes(60)), 10, "yoga", HallId.New(), leader);
        slot.OpenBooking();
        slot.ClearDomainEvents();
        _slots.AddAsync(slot, CancellationToken.None).GetAwaiter().GetResult();
        return slot;
    }

    private ReportLeaderCannotComeHandler Handler() => new(_slots, _instructors, _clock);

    [Fact]
    public async Task TheLinkedLeader_IsRecorded_AndTheEventIsRaised()
    {
        var slot = OpenClass(_leader.Id);

        await Handler().HandleAsync(new ReportLeaderCannotComeCommand(_tenant, slot.Id, _leaderActor), CancellationToken.None);

        Assert.Equal(Now, slot.LeaderCannotComeAtUtc);
        Assert.Single(slot.DomainEvents.OfType<SlotLeaderCannotCome>());
    }

    [Fact]
    public async Task APersonWhoLeadsAnotherClass_IsRefused()
    {
        var slot = OpenClass(StudioInstructorId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(new ReportLeaderCannotComeCommand(_tenant, slot.Id, _leaderActor), CancellationToken.None));

        Assert.Equal("schedule.not_the_leader", ex.Message);
        Assert.Null(slot.LeaderCannotComeAtUtc);
    }

    [Fact]
    public async Task APersonWithNoInstructorInTheStudio_IsRefused()
    {
        var slot = OpenClass(_leader.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(new ReportLeaderCannotComeCommand(_tenant, slot.Id, PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("schedule.not_the_leader", ex.Message);
    }

    [Fact]
    public async Task AnotherStudiosClass_IsNotFound()
    {
        var slot = OpenClass(_leader.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(new ReportLeaderCannotComeCommand(TenantId.New(), slot.Id, _leaderActor), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }
}
