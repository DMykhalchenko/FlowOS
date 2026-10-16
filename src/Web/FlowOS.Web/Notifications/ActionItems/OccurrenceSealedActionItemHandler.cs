// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// The class was sealed: nothing is left to mark, for anyone it was addressed to.
internal sealed class OccurrenceSealedActionItemHandler : ActionItemOutboxHandler<OccurrenceSealed>
{
    public override string EventType => typeof(OccurrenceSealed).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public OccurrenceSealedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(OccurrenceSealed domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, domainEvent.OccurrenceId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
