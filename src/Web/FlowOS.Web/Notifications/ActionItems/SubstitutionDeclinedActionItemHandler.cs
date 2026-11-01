// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S3/S4 (#7427) — the teacher declined: her item is DONE, and the class — still without a replacement — stays with the host as «Потрібна заміна» (ask another, or cancel). Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class SubstitutionDeclinedActionItemHandler : ActionItemOutboxHandler<SubstitutionDeclined>
{
    public override string EventType => typeof(SubstitutionDeclined).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly CreateActionItemHandler _create;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _time;

    public SubstitutionDeclinedActionItemHandler(ResolveActionItemsHandler resolve, CreateActionItemHandler create, IScheduleSlotRepository slots, TimeProvider time)
    {
        _resolve = resolve;
        _create = create;
        _slots = slots;
        _time = time;
    }

    protected override async Task HandleAsync(SubstitutionDeclined domainEvent, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.SubstitutionRequest,
                ActionItemSubjectKind.SubstitutionRequest,
                domainEvent.RequestId.Value,
                now),
            cancellationToken).ConfigureAwait(false);

        await LeaderNeededActionItems.OpenAsync(_create, _slots, domainEvent.TenantId, domainEvent.SlotId, now, cancellationToken).ConfigureAwait(false);
    }
}
