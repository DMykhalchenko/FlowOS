// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>DEC-451 — a person joins by the link. <paramref name="ClientId"/> is their client card in the space of the membership, resolved (or made) by the caller.</summary>
public sealed record AcceptMembershipInviteCommand(GiftCode Code, MembershipClientId ClientId, PlatformActorId Actor);

public sealed class AcceptMembershipInviteHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly IMembershipInviteRepository _invites;
    private readonly TimeProvider _clock;

    public AcceptMembershipInviteHandler(IMembershipRepository memberships, IMembershipInviteRepository invites, TimeProvider clock)
    {
        _memberships = memberships;
        _invites = invites;
        _clock = clock;
    }

    public async Task HandleAsync(AcceptMembershipInviteCommand command, CancellationToken cancellationToken)
    {
        var invite = await _invites.FindByCodeAsync(command.Code, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.invite_unavailable");

        var membership = await _memberships.FindAsync(invite.MembershipId, invite.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.invite_unavailable");

        var now = _clock.GetUtcNow();
        invite.Accept(command.Actor, now);
        membership.AddMember(command.ClientId, isChild: false, now);
        // Two links pressed at once must not pass the number of seats: the membership's own row version decides which one wins.
        _memberships.TouchForConcurrency(membership);
        // One unit of work: both repositories share the request's context, so the link is spent exactly when the person is added.
        await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
