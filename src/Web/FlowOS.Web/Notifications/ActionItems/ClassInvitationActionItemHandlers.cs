// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-394 (#9279) — «Марія Б. · Відповісти» in the STUDENT's «Потребує дії»: a teacher invited them to the teacher's own class. The recipient is the student (a person, answering
// for themselves), the subject is the BOOKING that holds the seat, the deadline is the answer's. The class start is the time the row shows. Opened only by BookingInvited, so a
// redelivery of the opening can never reopen an answered one (the item is unique per subject and a closed one never reopens).
internal sealed class BookingInvitedActionItemHandler : ActionItemOutboxHandler<BookingInvited>
{
    public override string EventType => typeof(BookingInvited).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IScheduleSlotStartLookup _starts;
    private readonly TimeProvider _time;

    public BookingInvitedActionItemHandler(CreateActionItemHandler create, IScheduleSlotStartLookup starts, TimeProvider time)
    {
        _create = create;
        _starts = starts;
        _time = time;
    }

    protected override async Task HandleAsync(BookingInvited domainEvent, CancellationToken cancellationToken)
    {
        var slot = new ScheduleSlotId(domainEvent.SlotId.Value);
        var starts = await _starts.GetStartsAsync([slot], cancellationToken).ConfigureAwait(false);

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantIdOrNull,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.StudentActorId.Value)),
                ActionItemType.ClassInvitation,
                ActionItemSubjectKind.Booking,
                domainEvent.BookingId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: domainEvent.ExpiresAtUtc,
                ClassStartsAtUtc: starts.TryGetValue(slot, out var start) ? start : null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

// The four ends of an invitation close the one item: the student accepted (the booking was confirmed — only an invitation has an item of this type, so any other booking
// closes nothing), declined, or the teacher withdrew it — DONE; the deadline passed — EXPIRED, the row that says so rather than that the person did the thing.
internal abstract class ClassInvitationEndedActionItemHandler<TEvent> : ActionItemOutboxHandler<TEvent>
{
    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    protected ClassInvitationEndedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected abstract Guid BookingOf(TEvent domainEvent);

    protected virtual bool AsExpired => false;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.ClassInvitation, ActionItemSubjectKind.Booking, BookingOf(domainEvent), _time.GetUtcNow(), AsExpired: AsExpired),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class BookingConfirmedClassInvitationActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ClassInvitationEndedActionItemHandler<BookingConfirmed>(resolve, time)
{
    public override string EventType => typeof(BookingConfirmed).FullName!;

    protected override Guid BookingOf(BookingConfirmed domainEvent) => domainEvent.BookingId.Value;
}

internal sealed class BookingInvitationDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ClassInvitationEndedActionItemHandler<BookingInvitationDeclined>(resolve, time)
{
    public override string EventType => typeof(BookingInvitationDeclined).FullName!;

    protected override Guid BookingOf(BookingInvitationDeclined domainEvent) => domainEvent.BookingId.Value;
}

internal sealed class BookingInvitationWithdrawnActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ClassInvitationEndedActionItemHandler<BookingInvitationWithdrawn>(resolve, time)
{
    public override string EventType => typeof(BookingInvitationWithdrawn).FullName!;

    protected override Guid BookingOf(BookingInvitationWithdrawn domainEvent) => domainEvent.BookingId.Value;
}

internal sealed class BookingInvitationExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ClassInvitationEndedActionItemHandler<BookingInvitationExpired>(resolve, time)
{
    public override string EventType => typeof(BookingInvitationExpired).FullName!;

    protected override bool AsExpired => true;

    protected override Guid BookingOf(BookingInvitationExpired domainEvent) => domainEvent.BookingId.Value;
}
