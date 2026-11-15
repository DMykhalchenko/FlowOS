// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S1 (#10431, board ActualSubst) — the leader said she cannot come: the class stays with its host as «Марія не зможе → Замінити» in «Потребує дії» — the same LeaderNeeded item a declined or
// lapsed request opens, closed by the same SlotLeaderReplaced. A class that is gone, cancelled or already begun gets none; a second report while the item stands changes nothing.
internal sealed class SlotLeaderCannotComeActionItemHandler : ActionItemOutboxHandler<SlotLeaderCannotCome>
{
    public override string EventType => typeof(SlotLeaderCannotCome).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _time;

    public SlotLeaderCannotComeActionItemHandler(CreateActionItemHandler create, IScheduleSlotRepository slots, TimeProvider time)
    {
        _create = create;
        _slots = slots;
        _time = time;
    }

    protected override Task HandleAsync(SlotLeaderCannotCome domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.TenantId is not { } tenant)
            return Task.CompletedTask;

        return LeaderNeededActionItems.OpenAsync(_create, _slots, tenant, domainEvent.SlotId, _time.GetUtcNow(), cancellationToken);
    }
}
