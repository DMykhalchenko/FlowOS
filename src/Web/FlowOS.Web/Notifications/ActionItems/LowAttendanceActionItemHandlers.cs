// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// «Вечірня віньяса · записано 2 з 12 · провести / перенести / скасувати» (D50-S4, #7677, board ScnWarn): the row stands from the low-attendance sweep (LowAttendanceWarningSweeper) and goes when the
// question is answered. A class cancelled — by the leader, the space or the «мало записів» rule — no longer needs a decision.
internal sealed class LowAttendanceOnClassCancelledActionItemHandler : ActionItemOutboxHandler<ClassCancelled>
{
    public override string EventType => typeof(ClassCancelled).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public LowAttendanceOnClassCancelledActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override Task HandleAsync(ClassCancelled domainEvent, CancellationToken cancellationToken) =>
        _resolve.HandleAsync(new ResolveActionItemsCommand(ActionItemType.LowAttendance, ActionItemSubjectKind.Slot, domainEvent.SlotId.Value, _time.GetUtcNow()), cancellationToken);
}

// A booking that brings the registered up to the class's own minimum answers the question by itself: nobody has to decide anything any more.
internal sealed class LowAttendanceOnBookingConfirmedActionItemHandler : ActionItemOutboxHandler<BookingConfirmed>
{
    public override string EventType => typeof(BookingConfirmed).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly IScheduleSlotRepository _slots;
    private readonly ISlotBookedCountReader _booked;
    private readonly TimeProvider _time;

    public LowAttendanceOnBookingConfirmedActionItemHandler(ResolveActionItemsHandler resolve, IScheduleSlotRepository slots, ISlotBookedCountReader booked, TimeProvider time)
    {
        _resolve = resolve;
        _slots = slots;
        _booked = booked;
        _time = time;
    }

    protected override async Task HandleAsync(BookingConfirmed domainEvent, CancellationToken cancellationToken)
    {
        var slotId = new ScheduleSlotId(domainEvent.SlotId.Value);
        if (await _slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false) is not { RemindBelowCount: { } min })
            return;

        if (await _booked.CountAsync(slotId, cancellationToken).ConfigureAwait(false) < min)
            return;

        await _resolve.HandleAsync(new ResolveActionItemsCommand(ActionItemType.LowAttendance, ActionItemSubjectKind.Slot, slotId.Value, _time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }
}
