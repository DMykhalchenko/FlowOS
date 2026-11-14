// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// DEC-406 (#10259) — a class may be born with an id chosen before it exists: the Google event of a Meet class is made first, under an event id derived from it.
public sealed class ScheduleSlotPreChosenIdTests
{
    [Fact]
    public void ADraft_IsBornWithTheIdItWasGiven()
    {
        var id = ScheduleSlotId.New();

        var slot = ScheduleSlot.CreateDraft(TenantId.New(), "Йога", slotId: id);

        Assert.Equal(id, slot.Id);
    }

    [Fact]
    public void ADraft_WithNoGivenId_GetsItsOwn_AndTwoDraftsNeverShareOne()
    {
        var first = ScheduleSlot.CreateDraft(TenantId.New(), "Йога");
        var second = ScheduleSlot.CreateDraft(TenantId.New(), "Йога");

        Assert.NotEqual(first.Id, second.Id);
    }
}
