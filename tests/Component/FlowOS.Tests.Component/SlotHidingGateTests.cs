// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Adapters;
using NSubstitute;
using Xunit;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #10012, DEC-139 — the host's answer to Booking's «is this class hidden?»: the SAME filter the public lists use. The practitioner who owns the class is the person the class «belongs to»; hidden everywhere → hidden; nobody hidden
// → bookable (the control on the same slot); a projection not seeded and a slot nobody finds are «not hidden» (the lists fail closed, the write does not — see ISlotHidingGate).
public sealed class SlotHidingGateTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly DateTimeOffset Start = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);

    private static (SlotHidingGate Gate, BookingSlotId Id) Build(FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors hidden, bool slotExists = true)
    {
        var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Hatha", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha", HallId.New(), ownedBy: SlotOwner.Practitioner(Teacher));
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<CancellationToken>()).Returns(slotExists ? slot : null);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        return (new SlotHidingGate(slots, hidden, instructors), new BookingSlotId(slot.Id.Value));
    }

    [Fact]
    public async Task AClassOwnedByAPersonHiddenEverywhere_IsHidden_WhileTheSameClassWithNobodyHiddenIsNot()
    {
        var (hiddenGate, hiddenId) = Build(FixedSchedulingHiddenActors.Hiding(Teacher));
        var (openGate, openId) = Build(new AllVisibleSchedulingHiddenActors());

        Assert.True(await hiddenGate.IsHiddenAsync(hiddenId, CancellationToken.None));
        Assert.False(await openGate.IsHiddenAsync(openId, CancellationToken.None));
    }

    [Fact]
    public async Task AClassOfSomeoneElseIsNotHidden_WhenAnotherPersonIs()
    {
        var (gate, id) = Build(FixedSchedulingHiddenActors.Hiding(new PlatformActorId(Guid.NewGuid())));

        Assert.False(await gate.IsHiddenAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task ANotSeededProjection_AndAnUnknownSlot_AreNotHiddenHere()
    {
        var (notSeededGate, notSeededId) = Build(FixedSchedulingHiddenActors.NotSeeded);
        var (unknownGate, unknownId) = Build(FixedSchedulingHiddenActors.Hiding(Teacher), slotExists: false);

        Assert.False(await notSeededGate.IsHiddenAsync(notSeededId, CancellationToken.None));
        Assert.False(await unknownGate.IsHiddenAsync(unknownId, CancellationToken.None));
    }
}
