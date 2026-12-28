// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>DEC-451 — the owner adds a child who has no account. <paramref name="ChildClientId"/> is the card the caller made in the space; <paramref name="ByClientId"/> is the owner's own.</summary>
public sealed record AddMembershipChildCommand(TenantId TenantId, MembershipId MembershipId, MembershipClientId ChildClientId, MembershipClientId ByClientId);

public sealed class AddMembershipChildHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly TimeProvider _clock;

    public AddMembershipChildHandler(IMembershipRepository memberships, TimeProvider clock)
    {
        _memberships = memberships;
        _clock = clock;
    }

    public async Task HandleAsync(AddMembershipChildCommand command, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (membership is null || membership.ClientId != command.ByClientId)
            throw new InvalidOperationException("membership.not_found");

        membership.AddMember(command.ChildClientId, isChild: true, _clock.GetUtcNow());
        // Two adds at once must not pass the number of seats.
        _memberships.TouchForConcurrency(membership);
        await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
