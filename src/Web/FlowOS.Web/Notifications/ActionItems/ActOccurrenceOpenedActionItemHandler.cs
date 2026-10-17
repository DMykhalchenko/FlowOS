// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// «Відмітити»: a class was opened, and whoever leads it has to mark who came — from the moment it is meant to END
// (D14-H11), so a mark made earlier from the slot sheet closes the item before it ever appears. The event carries both the
// end and the conductor (D24-A0-4), so nothing here asks Scheduling.
//
// A conductor who is a platform actor gets a personal item. With none named the host conducts, and the item belongs to the
// space — shown to the people of the studio on read (D24-Q9a). A class with no studio (DEC-364) has no tenant: its item is the
// conductor's own, with no tenant (ActionItem is INullableTenantOwned, DEC-361).
internal sealed class ActOccurrenceOpenedActionItemHandler : ActionItemOutboxHandler<ActOccurrenceOpened>
{
    public override string EventType => typeof(ActOccurrenceOpened).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;

    public ActOccurrenceOpenedActionItemHandler(CreateActionItemHandler create, TimeProvider time)
    {
        _create = create;
        _time = time;
    }

    protected override async Task HandleAsync(ActOccurrenceOpened domainEvent, CancellationToken cancellationToken)
    {
        ActionItemRecipient recipient;
        if (domainEvent.Conductor is { IsPlatformRooted: true } conductor)
            recipient = ActionItemRecipient.From(RecipientRef.ForActor(conductor.Opaque));
        else if (domainEvent.TenantId is { } space)
            recipient = ActionItemRecipient.ForSpace(space);
        else
            return; // DEC-364: a class with no studio and no named person has nobody to address — a space needs a tenant

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                recipient,
                ActionItemType.MarkAttendance,
                ActionItemSubjectKind.Occurrence,
                domainEvent.OccurrenceId.Value,
                VisibleFromUtc: domainEvent.ExpectedEndAt,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
