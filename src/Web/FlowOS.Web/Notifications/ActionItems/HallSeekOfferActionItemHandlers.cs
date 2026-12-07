// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X63b (#12320, board HallOfferSheet) — «Світлий зал · пропозиція · Переглянути» in the TEACHER's «Потребує дії»: a host offered a hall to their request. Addressed to the person, no tenant
// (the offer's own tenant is the host's); the subject is the OFFER. No deadline: it ends with the teacher's answer or with the request. Opened only by HallSeekOfferMade, so a redelivery can never
// reopen an answered one (the item is unique per subject and a closed one never reopens).
internal sealed class HallSeekOfferMadeActionItemHandler(CreateActionItemHandler create, TimeProvider time) : ActionItemOutboxHandler<HallSeekOfferMade>
{
    public override string EventType => typeof(HallSeekOfferMade).FullName!;

    protected override async Task HandleAsync(HallSeekOfferMade domainEvent, CancellationToken cancellationToken) =>
        await create.HandleAsync(
            new CreateActionItemCommand(
                null,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.TeacherActorId.Value)),
                ActionItemType.HallSeekOffer,
                ActionItemSubjectKind.HallSeekOffer,
                domainEvent.OfferId.Value,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
}

// The teacher's booking is DONE; their «Не підходить» is put away BY THE PERSON; an offer closed because the request was booked through another is EXPIRED, nobody's answer.
internal abstract class HallSeekOfferEndedActionItemHandler<TEvent>(ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TEvent>
{
    protected abstract Guid OfferOf(TEvent domainEvent);

    protected virtual bool AsExpired => false;

    protected virtual ActionItemClosedBy By => ActionItemClosedBy.Event;

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken) =>
        await resolve.HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.HallSeekOffer, ActionItemSubjectKind.HallSeekOffer, OfferOf(domainEvent), time.GetUtcNow(), AsExpired: AsExpired, ClosedBy: By),
            cancellationToken).ConfigureAwait(false);
}

internal sealed class HallSeekOfferBookedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekOfferEndedActionItemHandler<HallSeekOfferBooked>(resolve, time)
{
    public override string EventType => typeof(HallSeekOfferBooked).FullName!;

    protected override Guid OfferOf(HallSeekOfferBooked domainEvent) => domainEvent.OfferId.Value;

    protected override ActionItemClosedBy By => ActionItemClosedBy.Person;
}

internal sealed class HallSeekOfferDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekOfferEndedActionItemHandler<HallSeekOfferDeclined>(resolve, time)
{
    public override string EventType => typeof(HallSeekOfferDeclined).FullName!;

    protected override Guid OfferOf(HallSeekOfferDeclined domainEvent) => domainEvent.OfferId.Value;

    protected override bool AsExpired => true;

    protected override ActionItemClosedBy By => ActionItemClosedBy.Person;
}

internal sealed class HallSeekOfferClosedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekOfferEndedActionItemHandler<HallSeekOfferClosed>(resolve, time)
{
    public override string EventType => typeof(HallSeekOfferClosed).FullName!;

    protected override Guid OfferOf(HallSeekOfferClosed domainEvent) => domainEvent.OfferId.Value;

    protected override bool AsExpired => true;
}

// A request the teacher withdrew or that expired ends every live offer made to it without anyone answering them: each offer's row closes as one nobody answered. The offers themselves stay as
// they are — the host's list reads only offers of an OPEN request.
internal abstract class HallSeekRequestEndedOfferItemsHandler<TEvent>(IHallSeekOfferRepository offers, ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TEvent>
{
    protected abstract Guid RequestOf(TEvent domainEvent);

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        foreach (var offer in await offers.ListLiveForRequestAsync(HallSeekRequestId.From(RequestOf(domainEvent)), cancellationToken).ConfigureAwait(false))
            await resolve.HandleAsync(
                new ResolveActionItemsCommand(ActionItemType.HallSeekOffer, ActionItemSubjectKind.HallSeekOffer, offer.Id.Value, time.GetUtcNow(), AsExpired: true),
                cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class HallSeekRequestWithdrawnOfferItemsHandler(IHallSeekOfferRepository offers, ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekRequestEndedOfferItemsHandler<HallSeekRequestWithdrawn>(offers, resolve, time)
{
    public override string EventType => typeof(HallSeekRequestWithdrawn).FullName!;

    protected override Guid RequestOf(HallSeekRequestWithdrawn domainEvent) => domainEvent.RequestId.Value;
}

internal sealed class HallSeekRequestExpiredOfferItemsHandler(IHallSeekOfferRepository offers, ResolveActionItemsHandler resolve, TimeProvider time)
    : HallSeekRequestEndedOfferItemsHandler<HallSeekRequestExpired>(offers, resolve, time)
{
    public override string EventType => typeof(HallSeekRequestExpired).FullName!;

    protected override Guid RequestOf(HallSeekRequestExpired domainEvent) => domainEvent.RequestId.Value;
}
