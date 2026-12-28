// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>DEC-451 — the space adds its own client to a shared membership. The caller has checked the client is the space's.</summary>
public sealed record AddMembershipMemberCommand(TenantId TenantId, MembershipId MembershipId, MembershipClientId MemberClientId);

public sealed class AddMembershipMemberHandler
{
    private readonly IMembershipRepository _memberships;
    private readonly TimeProvider _clock;

    public AddMembershipMemberHandler(IMembershipRepository memberships, TimeProvider clock)
    {
        _memberships = memberships;
        _clock = clock;
    }

    public async Task HandleAsync(AddMembershipMemberCommand command, CancellationToken cancellationToken)
    {
        var membership = await _memberships.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.not_found");

        membership.AddMember(command.MemberClientId, isChild: false, _clock.GetUtcNow());
        // As with a link: two additions at once must not pass the number of seats.
        _memberships.TouchForConcurrency(membership);
        await _memberships.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
