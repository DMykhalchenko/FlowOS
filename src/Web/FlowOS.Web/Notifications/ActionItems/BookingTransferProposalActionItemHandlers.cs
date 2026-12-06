// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X69 (#12188; board ActualStudent) — «Перенести заняття · Відповісти» in the PERSON's «Потребує дії»: a space proposed to move their booking. The recipient is the person the
// proposal names, the subject is the PROPOSAL booking that holds the seat in the new class, the deadline is the answer's (two hours before the original class), and the time the row shows is
// the NEW class's start. Opened only by BookingTransferProposed, so a redelivery can never reopen an answered one (the item is unique per subject and a closed one never reopens).
internal sealed class BookingTransferProposedActionItemHandler : ActionItemOutboxHandler<BookingTransferProposed>
{
    public override string EventType => typeof(BookingTransferProposed).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly IScheduleSlotStartLookup _starts;
    private readonly TimeProvider _time;

    public BookingTransferProposedActionItemHandler(CreateActionItemHandler create, IScheduleSlotStartLookup starts, TimeProvider time)
    {
        _create = create;
        _starts = starts;
        _time = time;
    }

    protected override async Task HandleAsync(BookingTransferProposed domainEvent, CancellationToken cancellationToken)
    {
        var slot = new ScheduleSlotId(domainEvent.SlotId.Value);
        var starts = await _starts.GetStartsAsync([slot], cancellationToken).ConfigureAwait(false);

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantIdOrNull,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.AnswerActorId.Value)),
                ActionItemType.BookingTransferProposal,
                ActionItemSubjectKind.Booking,
                domainEvent.BookingId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: domainEvent.ExpiresAtUtc,
                ClassStartsAtUtc: starts.TryGetValue(slot, out var start) ? start : null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

// The four ends of a proposal close the one item: the person agreed (the held seat was confirmed — BookingConfirmed of that booking; any other booking has no item of this type, so it closes
// nothing), kept the booking, or the space withdrew it — DONE; the deadline passed — EXPIRED, the row that says so rather than that the person did the thing.
internal abstract class BookingTransferProposalEndedActionItemHandler<TEvent> : ActionItemOutboxHandler<TEvent>
{
    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    protected BookingTransferProposalEndedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected abstract Guid BookingOf(TEvent domainEvent);

    protected virtual bool AsExpired => false;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.BookingTransferProposal, ActionItemSubjectKind.Booking, BookingOf(domainEvent), _time.GetUtcNow(), AsExpired: AsExpired),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class BookingConfirmedTransferProposalActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : BookingTransferProposalEndedActionItemHandler<BookingConfirmed>(resolve, time)
{
    public override string EventType => typeof(BookingConfirmed).FullName!;

    protected override Guid BookingOf(BookingConfirmed domainEvent) => domainEvent.BookingId.Value;
}

internal sealed class BookingTransferDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : BookingTransferProposalEndedActionItemHandler<BookingTransferDeclined>(resolve, time)
{
    public override string EventType => typeof(BookingTransferDeclined).FullName!;

    protected override Guid BookingOf(BookingTransferDeclined domainEvent) => domainEvent.BookingId.Value;
}

internal sealed class BookingTransferWithdrawnActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : BookingTransferProposalEndedActionItemHandler<BookingTransferWithdrawn>(resolve, time)
{
    public override string EventType => typeof(BookingTransferWithdrawn).FullName!;

    protected override Guid BookingOf(BookingTransferWithdrawn domainEvent) => domainEvent.BookingId.Value;
}

internal sealed class BookingTransferExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : BookingTransferProposalEndedActionItemHandler<BookingTransferExpired>(resolve, time)
{
    public override string EventType => typeof(BookingTransferExpired).FullName!;

    protected override bool AsExpired => true;

    protected override Guid BookingOf(BookingTransferExpired domainEvent) => domainEvent.BookingId.Value;
}
