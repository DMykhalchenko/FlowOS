// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>DEC-451 — the owner removes a member, or a member leaves. <paramref name="ByClientId"/> is the actor's own client card in the space.</summary>
public sealed record RemoveMembershipMemberCommand(TenantId TenantId, MembershipId MembershipId, MembershipClientId MemberClientId, MembershipClientId ByClientId);

public sealed class RemoveMembershipMemberHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly TimeProvider _clock;

    public RemoveMembershipMemberHandler(IMembershipRepository memberships, TimeProvider clock)
    {
        _memberships = memberships;
        _clock = clock;
    }

    public async Task HandleAsync(RemoveMembershipMemberCommand command, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (membership is null || (membership.ClientId != command.ByClientId && command.ByClientId != command.MemberClientId))
            throw new InvalidOperationException("membership.not_found");

        membership.RemoveMember(command.MemberClientId, _clock.GetUtcNow());
        await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
