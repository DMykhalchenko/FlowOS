// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X63q (#12147, board ActualSeekMatch) — each class of a match notice is a row of the student's «Потребує дії» until they book it or it starts. The flag is asked by the sweep that raised the event.
internal sealed class SeekMatchActionItemHandler(CreateActionItemHandler create, IScheduleSlotStartLookup starts, TimeProvider time)
    : ActionItemOutboxHandler<SeekMatchFound>
{
    public override string EventType => typeof(SeekMatchFound).FullName!;

    protected override async Task HandleAsync(SeekMatchFound domainEvent, CancellationToken cancellationToken)
    {
        var startOf = await starts.GetStartsAsync([.. domainEvent.Items.Select(i => new ScheduleSlotId(i.SlotId))], cancellationToken).ConfigureAwait(false);
        foreach (var item in domainEvent.Items)
        {
            // A class gone or already under way by the time the event is delivered is not offered.
            if (!startOf.TryGetValue(new ScheduleSlotId(item.SlotId), out var start) || start <= time.GetUtcNow())
                continue;

            await create.HandleAsync(
                new CreateActionItemCommand(
                    null,
                    ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.StudentId.Value)),
                    ActionItemType.SeekMatch,
                    ActionItemSubjectKind.Slot,
                    item.SlotId,
                    VisibleFromUtc: domainEvent.OccurredAtUtc,
                    DeadlineUtc: start,
                    ClassStartsAtUtc: start,
                    Now: time.GetUtcNow()),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
