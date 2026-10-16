// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// A mark made EARLY from the slot sheet closes «Відмітити» before it becomes visible (D14-H11, D24-Q11). This event is the
// one that does it: it carries the occurrence already, where AttendanceMarked gets its OccurrenceId only at seal, when
// OccurrenceSealed closes the item anyway. Only a student counts — the teacher or the host being present is not the mark.
internal sealed class ParticipantMarkedPresentActionItemHandler : ActionItemOutboxHandler<ParticipantMarkedPresent>
{
    public override string EventType => typeof(ParticipantMarkedPresent).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public ParticipantMarkedPresentActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(ParticipantMarkedPresent domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.Role != ActRole.Student)
            return;

        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, domainEvent.OccurrenceId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
