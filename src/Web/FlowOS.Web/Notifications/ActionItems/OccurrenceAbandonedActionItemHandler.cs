// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// The class did not happen: there is nothing to mark.
internal sealed class OccurrenceAbandonedActionItemHandler : ActionItemOutboxHandler<OccurrenceAbandoned>
{
    public override string EventType => typeof(OccurrenceAbandoned).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public OccurrenceAbandonedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(OccurrenceAbandoned domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, domainEvent.OccurrenceId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
