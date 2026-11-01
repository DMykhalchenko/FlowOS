// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S4 (#7427) — «Потрібна заміна»: the class has no replacement because the teacher declined or let the request lapse, so it stays with the host in
// «Потребує дії» (ask another, or cancel the class). Addressed to the space; the subject is the CLASS, so the item outlives any one request. Shared by the two events that
// open it and by the events that close it.
internal static class LeaderNeededActionItems
{
    // Opens the item with the class start as its deadline. A class that is gone, cancelled or already begun needs no replacement and gets no item.
    internal static async Task OpenAsync(
        CreateActionItemHandler create, IScheduleSlotRepository slots, TenantId tenant, ScheduleSlotId slotId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var slot = await slots.FindAsync(slotId, tenant, cancellationToken).ConfigureAwait(false);
        if (slot is not { TimeRange: { } range } || range.StartUtc <= now || slot.Status == FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Cancelled)
            return;

        await create.HandleAsync(
            new CreateActionItemCommand(
                tenant,
                ActionItemRecipient.ForSpace(tenant),
                ActionItemType.LeaderNeeded,
                ActionItemSubjectKind.Slot,
                slotId.Value,
                VisibleFromUtc: now,
                DeadlineUtc: range.StartUtc,
                ClassStartsAtUtc: range.StartUtc,
                Now: now),
            cancellationToken).ConfigureAwait(false);
    }

    internal static Task CloseAsync(ResolveActionItemsHandler resolve, ScheduleSlotId slotId, DateTimeOffset now, CancellationToken cancellationToken)
        => resolve.HandleAsync(new ResolveActionItemsCommand(ActionItemType.LeaderNeeded, ActionItemSubjectKind.Slot, slotId.Value, now), cancellationToken);
}
