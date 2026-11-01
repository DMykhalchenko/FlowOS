// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S4 (#7427) — the class has a new leader, so «Потрібна заміна» is answered and closes. Closing an item that is closed, or never opened, changes nothing.
internal sealed class SlotLeaderReplacedActionItemHandler : ActionItemOutboxHandler<SlotLeaderReplaced>
{
    public override string EventType => typeof(SlotLeaderReplaced).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public SlotLeaderReplacedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override Task HandleAsync(SlotLeaderReplaced domainEvent, CancellationToken cancellationToken)
        => LeaderNeededActionItems.CloseAsync(_resolve, domainEvent.SlotId, _time.GetUtcNow(), cancellationToken);
}
