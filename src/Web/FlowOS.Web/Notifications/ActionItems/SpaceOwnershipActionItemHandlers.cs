// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #13414 (board ActualOwnershipOffer) — «Власність · Простір Дихання» in the OFFERED administrator's «Потребує дії». No deadline: an offer does not lapse, the owner takes it back.
internal sealed class SpaceOwnershipOfferedActionItemHandler(CreateActionItemHandler create, TimeProvider time) : ActionItemOutboxHandler<SpaceOwnershipOffered>
{
    public override string EventType => typeof(SpaceOwnershipOffered).FullName!;

    protected override async Task HandleAsync(SpaceOwnershipOffered domainEvent, CancellationToken cancellationToken)
    {
        await create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.Space,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.Candidate.Value)),
                ActionItemType.SpaceOwnershipOffer,
                ActionItemSubjectKind.SpaceMember,
                domainEvent.MemberId,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

internal abstract class SpaceOwnershipEndedActionItemHandler<TEvent>(ResolveActionItemsHandler resolve, TimeProvider time) : ActionItemOutboxHandler<TEvent>
{
    protected abstract Guid MemberOf(TEvent domainEvent);

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        await resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.SpaceOwnershipOffer, ActionItemSubjectKind.SpaceMember, MemberOf(domainEvent), time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class SpaceOwnershipTransferredActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SpaceOwnershipEndedActionItemHandler<SpaceOwnershipTransferred>(resolve, time)
{
    public override string EventType => typeof(SpaceOwnershipTransferred).FullName!;

    protected override Guid MemberOf(SpaceOwnershipTransferred domainEvent) => domainEvent.MemberId;
}

internal sealed class SpaceOwnershipOfferDeclinedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SpaceOwnershipEndedActionItemHandler<SpaceOwnershipOfferDeclined>(resolve, time)
{
    public override string EventType => typeof(SpaceOwnershipOfferDeclined).FullName!;

    protected override Guid MemberOf(SpaceOwnershipOfferDeclined domainEvent) => domainEvent.MemberId;
}

internal sealed class SpaceOwnershipOfferWithdrawnActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SpaceOwnershipEndedActionItemHandler<SpaceOwnershipOfferWithdrawn>(resolve, time)
{
    public override string EventType => typeof(SpaceOwnershipOfferWithdrawn).FullName!;

    protected override Guid MemberOf(SpaceOwnershipOfferWithdrawn domainEvent) => domainEvent.MemberId;
}
