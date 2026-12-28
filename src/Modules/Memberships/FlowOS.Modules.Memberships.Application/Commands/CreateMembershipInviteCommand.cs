// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>DEC-451 — the owner asks for a link. <paramref name="OwnerClientId"/> is the actor's own client card in the space, resolved by the caller from the account.</summary>
public sealed record CreateMembershipInviteCommand(TenantId TenantId, MembershipId MembershipId, MembershipClientId OwnerClientId, PlatformActorId Actor);

public sealed class CreateMembershipInviteHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly IMembershipInviteRepository _invites;
    private readonly TimeProvider _clock;

    public CreateMembershipInviteHandler(IMembershipRepository memberships, IMembershipInviteRepository invites, TimeProvider clock)
    {
        _memberships = memberships;
        _invites = invites;
        _clock = clock;
    }

    public async Task<GiftCode> HandleAsync(CreateMembershipInviteCommand command, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (membership is null || membership.ClientId != command.OwnerClientId)
            throw new InvalidOperationException("membership.not_found");

        if (!membership.IsShared)
            throw new InvalidOperationException("membership.not_shared");

        if (membership.Members.Count + 1 >= membership.Seats)
            throw new InvalidOperationException("membership.members_full");

        var invite = MembershipInvite.Create(command.TenantId, command.MembershipId, command.Actor, GiftCode.New(), _clock.GetUtcNow());
        await _invites.AddAsync(invite, cancellationToken).ConfigureAwait(false);
        await _invites.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return invite.Code;
    }
}
