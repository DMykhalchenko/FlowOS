// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// TRC-ICAL-FEED-001 (#4403) — SetSessionIncludeInPublicFeed from the task's Command/Query Scope.
public sealed class SetSlotIncludeInPublicFeedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly HallId Space = HallId.New();
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(12);

    [Fact]
    public async Task SetFalse_ExcludesSlotFromFeed()
    {
        var repo = new FakeScheduleSlotRepository();
        var slot = ScheduleSlot.Create(Tenant, "Private Workshop", new TimeRange(Now.AddHours(1), Now.AddHours(2)), 10, "Hatha", Space);
        await repo.AddAsync(slot, CancellationToken.None);

        var handler = new SetSlotIncludeInPublicFeedHandler(repo);
        var dto = await handler.HandleAsync(
            new SetSlotIncludeInPublicFeedCommand(Tenant, slot.Id, false), CancellationToken.None);

        Assert.False(slot.IncludeInPublicFeed);
        Assert.NotNull(dto);
    }

    [Fact]
    public async Task UnknownSlot_ThrowsSlotNotFound()
    {
        var repo = new FakeScheduleSlotRepository();

        var handler = new SetSlotIncludeInPublicFeedHandler(repo);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetSlotIncludeInPublicFeedCommand(Tenant, ScheduleSlotId.New(), false), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
    }
}
