// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// «Приєднатися» (D17-O2, DEC-232, #7376): a participant with a confirmed booking on an ONLINE class gets the action from 15 minutes
// before the start (D17 §7: the −30 min window of the link in the domain is unchanged — 15 is only when the ROW appears) until the
// class ends. The item is addressed to the booker as the booking names them: a CRM client ref for a studio booking, the person's own
// ref for a class with no studio. Hybrid is not offered an item yet: which participants chose the room is the booking's AttendanceMode
// (DEC-233 item 5), and giving an in-person attendee a «join» row would be wrong — it follows with that field.
internal static class JoinOnlineRecipient
{
    public static ActionItemRecipient Of(BookingSubject subject) =>
        ActionItemRecipient.From(subject.Kind == BookingSubjectKind.Client
            ? RecipientRef.ForClient(subject.Id)
            : RecipientRef.ForActor(subject.Id));
}

internal sealed class JoinOnlineOnBookingConfirmedActionItemHandler : ActionItemOutboxHandler<BookingConfirmed>
{
    public static readonly TimeSpan VisibleLead = TimeSpan.FromMinutes(15);

    public override string EventType => typeof(BookingConfirmed).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _time;

    public JoinOnlineOnBookingConfirmedActionItemHandler(CreateActionItemHandler create, IScheduleSlotRepository slots, TimeProvider time)
    {
        _create = create;
        _slots = slots;
        _time = time;
    }

    protected override async Task HandleAsync(BookingConfirmed domainEvent, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(new ScheduleSlotId(domainEvent.SlotId.Value), cancellationToken).ConfigureAwait(false);

        // Gone, cancelled or not online: nothing to join. A class that has already ended has nothing left to show either.
        var now = _time.GetUtcNow();
        if (slot is not { Format: ClassFormat.Online, Status: not ScheduleSlotStatus.Cancelled } || slot.ScheduledRange.EndUtc <= now)
            return;

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantIdOrNull,
                JoinOnlineRecipient.Of(domainEvent.Subject),
                ActionItemType.JoinOnline,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                VisibleFromUtc: slot.ScheduledRange.StartUtc - VisibleLead,
                DeadlineUtc: slot.ScheduledRange.EndUtc,
                ClassStartsAtUtc: slot.ScheduledRange.StartUtc,
                Now: now),
            cancellationToken).ConfigureAwait(false);
    }
}

// The booking is gone (cancelled by the person, the studio, or because the class was cancelled): the row goes with it.
internal sealed class JoinOnlineOnBookingCancelledActionItemHandler : ActionItemOutboxHandler<BookingCancelled>
{
    public override string EventType => typeof(BookingCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public JoinOnlineOnBookingCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(BookingCancelled domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.JoinOnline,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                _time.GetUtcNow(),
                RecipientRef: JoinOnlineRecipient.Of(domainEvent.Subject).Value),
            cancellationToken).ConfigureAwait(false);
    }
}

// The class itself is cancelled: every «Приєднатися» / «Відкрити» on it goes — the host's and the instructor's (which no booking event
// reaches) and the participants' (BookingCancelled closes those too, and closing a closed item changes nothing).
internal sealed class JoinOnlineOnClassCancelledActionItemHandler : ActionItemOutboxHandler<ClassCancelled>
{
    public override string EventType => typeof(ClassCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public JoinOnlineOnClassCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(ClassCancelled domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.JoinOnline, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
