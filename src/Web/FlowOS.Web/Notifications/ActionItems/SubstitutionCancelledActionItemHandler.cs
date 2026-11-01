// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S3/S4 (#7427) — the host withdrew the request while it was Pending: the teacher's item closes. Closing an item that is closed, or that was never opened, changes nothing.
internal sealed class SubstitutionCancelledActionItemHandler : ActionItemOutboxHandler<SubstitutionCancelled>
{
    public override string EventType => typeof(SubstitutionCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public SubstitutionCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(SubstitutionCancelled domainEvent, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.SubstitutionRequest,
                ActionItemSubjectKind.SubstitutionRequest,
                domainEvent.RequestId.Value,
                now),
            cancellationToken).ConfigureAwait(false);
    }
}
