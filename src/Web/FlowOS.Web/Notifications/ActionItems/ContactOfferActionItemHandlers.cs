// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-422 item 7 (D52-V4, D52-X7b, boards ContactOpenOnce / ActualContact) — «Ваші контакти закриті» in the person's «Потребує дії»: the one-time offer to show the contact to their teachers. Addressed to the person, no space; the subject is
// their STUDENT PROFILE. Opened by StudentContactOfferMade and closed by the person's answer; the item is unique per subject and a closed one never reopens, so a redelivery can never offer twice. No deadline: the offer is
// made once and waits for the person's word.
internal sealed class ContactOfferMadeActionItemHandler : ActionItemOutboxHandler<StudentContactOfferMade>
{
    public override string EventType => typeof(StudentContactOfferMade).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;

    public ContactOfferMadeActionItemHandler(CreateActionItemHandler create, TimeProvider time)
    {
        _create = create;
        _time = time;
    }

    protected override async Task HandleAsync(StudentContactOfferMade domainEvent, CancellationToken cancellationToken)
    {
        await _create.HandleAsync(
            new CreateActionItemCommand(
                null,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.ActorId.Value)),
                ActionItemType.ContactOffer,
                ActionItemSubjectKind.StudentProfile,
                domainEvent.ProfileId.Value,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

// The two answers close the one item — DONE either way (the offer has no deadline, so nothing expires).
internal abstract class ContactOfferAnsweredActionItemHandler<TEvent> : ActionItemOutboxHandler<TEvent>
{
    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    protected ContactOfferAnsweredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected abstract Guid ProfileOf(TEvent domainEvent);

    // «Не зараз» closes the row as put off BY THE PERSON, a lapse closes it as lapsed (D52-X7c); «Показати» closes it as done. The board ActualContact reads them «контакти відкрито» / «відкладено».
    protected virtual bool AsExpired => false;

    protected virtual ActionItemClosedBy ClosedBy => ActionItemClosedBy.Event;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.ContactOffer, ActionItemSubjectKind.StudentProfile, ProfileOf(domainEvent), _time.GetUtcNow(), AsExpired: AsExpired, ClosedBy: ClosedBy),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ContactOfferDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ContactOfferAnsweredActionItemHandler<StudentContactOfferDeclined>(resolve, time)
{
    public override string EventType => typeof(StudentContactOfferDeclined).FullName!;

    protected override bool AsExpired => true;

    protected override ActionItemClosedBy ClosedBy => ActionItemClosedBy.Person;

    protected override Guid ProfileOf(StudentContactOfferDeclined domainEvent) => domainEvent.ProfileId.Value;
}

internal sealed class ContactOfferOpenedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ContactOfferAnsweredActionItemHandler<StudentContactOfferOpened>(resolve, time)
{
    public override string EventType => typeof(StudentContactOfferOpened).FullName!;

    protected override Guid ProfileOf(StudentContactOfferOpened domainEvent) => domainEvent.ProfileId.Value;
}

// D52-X7c: nobody answered in thirty days. The offer counts as declined, and its row closes as lapsed.
internal sealed class ContactOfferExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ContactOfferAnsweredActionItemHandler<StudentContactOfferExpired>(resolve, time)
{
    public override string EventType => typeof(StudentContactOfferExpired).FullName!;

    protected override bool AsExpired => true;

    protected override Guid ProfileOf(StudentContactOfferExpired domainEvent) => domainEvent.ProfileId.Value;
}
