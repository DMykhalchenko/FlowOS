// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-257 (#9859, board ActualAccessInvite) — «Доступ · Простір Дихання» in the INVITED person's «Потребує дії»: the owner of a space invited them to administer it. The recipient is the
// person, the subject is the SpaceMember row that holds the invitation, the item's tenant is the space (the sheet reads it). No deadline: an invitation does not lapse, the owner takes
// it back. Opened only by SpaceAdministratorInvited, so a redelivery can never reopen an answered one (the item is unique per subject and a closed one never reopens).
internal sealed class SpaceAdministratorInvitedActionItemHandler : ActionItemOutboxHandler<SpaceAdministratorInvited>
{
    public override string EventType => typeof(SpaceAdministratorInvited).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;

    public SpaceAdministratorInvitedActionItemHandler(CreateActionItemHandler create, TimeProvider time)
    {
        _create = create;
        _time = time;
    }

    protected override async Task HandleAsync(SpaceAdministratorInvited domainEvent, CancellationToken cancellationToken)
    {
        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.Space,
                ActionItemRecipient.From(RecipientRef.ForActor(domainEvent.Invitee.Value)),
                ActionItemType.SpaceAccessInvitation,
                ActionItemSubjectKind.SpaceMember,
                domainEvent.MemberId,
                VisibleFromUtc: domainEvent.OccurredAtUtc,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

// The two ends of an invitation close the one item: the person accepted, or the owner took it back — DONE either way (an invitation has no deadline, so nothing expires).
internal abstract class SpaceInvitationEndedActionItemHandler<TEvent> : ActionItemOutboxHandler<TEvent>
{
    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    protected SpaceInvitationEndedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected abstract Guid MemberOf(TEvent domainEvent);

    protected override async Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.SpaceAccessInvitation, ActionItemSubjectKind.SpaceMember, MemberOf(domainEvent), _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class SpaceInvitationAcceptedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SpaceInvitationEndedActionItemHandler<SpaceInvitationAccepted>(resolve, time)
{
    public override string EventType => typeof(SpaceInvitationAccepted).FullName!;

    protected override Guid MemberOf(SpaceInvitationAccepted domainEvent) => domainEvent.MemberId;
}

internal sealed class SpaceInvitationWithdrawnActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    : SpaceInvitationEndedActionItemHandler<SpaceInvitationWithdrawn>(resolve, time)
{
    public override string EventType => typeof(SpaceInvitationWithdrawn).FullName!;

    protected override Guid MemberOf(SpaceInvitationWithdrawn domainEvent) => domainEvent.MemberId;
}
