// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Notifications.ActionItems;

// «Вечірня віньяса · заміна» (DEC-255 D21-S5, #7432, board SubstStudent): the booked person's row after the leader of their class was replaced. Opened for every CONFIRMED booking made
// before the change (a booking made after it knew who leads — the same rule Booking.CancelBecauseLeaderReplaced ends in), addressed to the booker as the booking names them (a CRM client ref
// for a studio booking, the person's own ref for a class with no studio). The row opens the class, where the sheet offers «Скасувати безкоштовно / Залишитись».
internal sealed class LeaderChangedOnSlotLeaderReplacedActionItemHandler : ActionItemOutboxHandler<SlotLeaderReplaced>
{
    public override string EventType => typeof(SlotLeaderReplaced).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly TimeProvider _time;

    public LeaderChangedOnSlotLeaderReplacedActionItemHandler(CreateActionItemHandler create, IBookingRepository bookings, IScheduleSlotRepository slots, TimeProvider time)
    {
        _create = create;
        _bookings = bookings;
        _slots = slots;
        _time = time;
    }

    protected override async Task HandleAsync(SlotLeaderReplaced domainEvent, CancellationToken cancellationToken)
    {
        // A class with no studio has no booking this module reads by tenant; a class that is gone, cancelled or begun has nothing left to review.
        if (domainEvent.TenantId is not { } tenant)
            return;

        var slot = await _slots.FindAsync(domainEvent.SlotId, tenant, cancellationToken).ConfigureAwait(false);
        var now = _time.GetUtcNow();
        if (slot is not { TimeRange: { } range, Status: not ScheduleSlotStatus.Cancelled } || range.StartUtc <= now)
            return;

        var bookings = await _bookings.GetBySlotAsync(tenant, new BookingSlotId(domainEvent.SlotId.Value), cancellationToken).ConfigureAwait(false);
        foreach (var booking in bookings.Where(b => b.Status == BookingStatus.Confirmed && b.RequestedAtUtc < domainEvent.OccurredAtUtc))
        {
            await _create.HandleAsync(
                new CreateActionItemCommand(
                    tenant,
                    LeaderChangedRecipient.Of(booking.SubjectKind, booking.SubjectId),
                    ActionItemType.LeaderChanged,
                    ActionItemSubjectKind.Slot,
                    domainEvent.SlotId.Value,
                    VisibleFromUtc: domainEvent.OccurredAtUtc,
                    DeadlineUtc: range.StartUtc,
                    ClassStartsAtUtc: range.StartUtc,
                    Now: now),
                cancellationToken).ConfigureAwait(false);
        }
    }
}

internal static class LeaderChangedRecipient
{
    public static ActionItemRecipient Of(BookingSubjectKind kind, Guid id) =>
        ActionItemRecipient.From(kind == BookingSubjectKind.Client ? RecipientRef.ForClient(id) : RecipientRef.ForActor(id));
}

// The booking is gone (the person left, the studio cancelled it, or the class was cancelled): the row goes with it.
internal sealed class LeaderChangedOnBookingCancelledActionItemHandler : ActionItemOutboxHandler<BookingCancelled>
{
    public override string EventType => typeof(BookingCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public LeaderChangedOnBookingCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override Task HandleAsync(BookingCancelled domainEvent, CancellationToken cancellationToken) =>
        _resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.LeaderChanged,
                ActionItemSubjectKind.Slot,
                domainEvent.SlotId.Value,
                _time.GetUtcNow(),
                RecipientRef: JoinOnlineRecipient.Of(domainEvent.Subject).Value),
            cancellationToken);
}

// The class itself is cancelled: every «заміна» row on it goes.
internal sealed class LeaderChangedOnClassCancelledActionItemHandler : ActionItemOutboxHandler<ClassCancelled>
{
    public override string EventType => typeof(ClassCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public LeaderChangedOnClassCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override Task HandleAsync(ClassCancelled domainEvent, CancellationToken cancellationToken) =>
        _resolve.HandleAsync(new ResolveActionItemsCommand(ActionItemType.LeaderChanged, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()), cancellationToken);
}
