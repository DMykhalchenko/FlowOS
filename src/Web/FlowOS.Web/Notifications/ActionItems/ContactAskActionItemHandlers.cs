// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-422 (D52-V3, #11042, boards ContactAsk / DeskContactAsk) — «Запит контактів» in the ASKED person's «Потребує дії»: a space or a teacher asked them to open their contact. The recipient is the person (a platform actor), the subject
// is the CONTACT REQUEST. The item's tenant is the space for a space asker and NONE for a teacher asker — ActionItem is INullableTenantOwned, and a teacher has no space of their own. No deadline: an unanswered ask waits. Opened only
// by ContactAsked, so a redelivery can never reopen an answered one (the item is unique per subject and a closed one never reopens).
internal sealed class ContactAskedActionItemHandler : ActionItemOutboxHandler<ContactAsked>
{
    public override string EventType => typeof(ContactAsked).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;

    public ContactAskedActionItemHandler(CreateActionItemHandler create, TimeProvider time)
    {
        _create = create;
        _time = time;
    }

    protected override async Task HandleAsync(ContactAsked domainEvent, CancellationToken cancellationToken)
    {
        TenantId? space = domainEvent.Asker.Kind == ContactAskerKind.Space ? new TenantId(domainEvent.Asker.Id) : null;

        await _create.HandleAsync(
            new CreateActionItemCommand(
                space,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.StudentId.Value)),
                ActionItemType.ContactAsk,
                ActionItemSubjectKind.ContactRequest,
                domainEvent.RequestId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

// The two answers close the one item — DONE either way (an ask has no deadline, so nothing expires), and the default ClosedBy of an event is right for both.
internal abstract class ContactAskAnsweredActionItemHandler<TEvent> : ActionItemOutboxHandler<TEvent>
{
    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    protected ContactAskAnsweredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected abstract Guid RequestOf(TEvent domainEvent);

    // An ask nobody answered did not get its thing done: the item closes as Expired, an informational row, not one that says the person answered.
    protected virtual bool AsExpired => false;

    // «Не зараз» closes the row as put off BY THE PERSON (the board ActualContact reads it «відкладено»); the opening answer closes it as done.
    protected virtual ActionItemClosedBy ClosedBy => ActionItemClosedBy.Event;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.ContactAsk, ActionItemSubjectKind.ContactRequest, RequestOf(domainEvent), _time.GetUtcNow(), AsExpired: AsExpired, ClosedBy: ClosedBy),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ContactAskOpenedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ContactAskAnsweredActionItemHandler<ContactAskOpened>(resolve, time)
{
    public override string EventType => typeof(ContactAskOpened).FullName!;

    protected override Guid RequestOf(ContactAskOpened domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class ContactAskDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ContactAskAnsweredActionItemHandler<ContactAskDeclined>(resolve, time)
{
    public override string EventType => typeof(ContactAskDeclined).FullName!;

    protected override bool AsExpired => true;

    protected override ActionItemClosedBy ClosedBy => ActionItemClosedBy.Person;

    protected override Guid RequestOf(ContactAskDeclined domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class ContactAskExpiredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : ContactAskAnsweredActionItemHandler<ContactAskExpired>(resolve, time)
{
    public override string EventType => typeof(ContactAskExpired).FullName!;

    protected override bool AsExpired => true;

    protected override Guid RequestOf(ContactAskExpired domainEvent) => domainEvent.RequestId.Value;
}
