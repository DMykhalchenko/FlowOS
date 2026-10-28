// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// «Обрати новий час» (D52-R15, DEC-385, #7347): a class moved after an alarm waits for its host to choose the new time. Opened by ClassMovedPending, closed by
// the new time or by the class being cancelled. The item is addressed to the space; a class with no studio has no space, so it is addressed to the practitioner
// who owns it. There is no deadline — nothing lapses, the class waits — and the class's time in the row is the time it was moved from.
internal sealed class MovedClassOnClassMovedPendingActionItemHandler : ActionItemOutboxHandler<ClassMovedPending>
{
    public override string EventType => typeof(ClassMovedPending).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _time;

    public MovedClassOnClassMovedPendingActionItemHandler(CreateActionItemHandler create, IScheduleSlotRepository slots, TimeProvider time)
    {
        _create = create;
        _slots = slots;
        _time = time;
    }

    protected override async Task HandleAsync(ClassMovedPending domainEvent, CancellationToken cancellationToken)
    {
        // At-least-once delivery may replay this after the host already chose a time or cancelled: make the item only while the class still waits.
        var slot = await _slots.FindByIdAsync(domainEvent.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is not { Status: ScheduleSlotStatus.MovedPending })
            return;

        var recipient = domainEvent.TenantId is { } tenant
            ? ActionItemRecipient.ForSpace(tenant)
            : ActionItemRecipient.From(RecipientRef.ForActor(slot.Owner.Id));

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                recipient,
                ActionItemType.MovedClass,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                VisibleFromUtc: domainEvent.MovedAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: domainEvent.WasStartUtc,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class MovedClassOnNewTimeChosenActionItemHandler : ActionItemOutboxHandler<ClassNewTimeChosen>
{
    public override string EventType => typeof(ClassNewTimeChosen).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public MovedClassOnNewTimeChosenActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(ClassNewTimeChosen domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MovedClass, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class MovedClassOnClassCancelledActionItemHandler : ActionItemOutboxHandler<ClassCancelled>
{
    public override string EventType => typeof(ClassCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public MovedClassOnClassCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(ClassCancelled domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.MovedClass, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
