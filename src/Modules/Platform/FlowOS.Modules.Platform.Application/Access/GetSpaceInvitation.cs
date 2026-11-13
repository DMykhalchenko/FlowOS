// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;

namespace FlowOS.Modules.Platform.Application.Access;

/// <summary>What the invited person is shown: who invited them. The space is the one they were invited to.</summary>
public sealed record SpaceInvitationInfo(PlatformActorId InvitedBy);

public sealed record GetSpaceInvitationQuery(TenantId Space, PlatformActorId Invitee);

/// <summary>An invitation that is no longer waiting — accepted, withdrawn, or never made to this person — is not there: the answer is null.</summary>
public sealed class GetSpaceInvitationHandler(ISpaceAccessStore store)
{
    public async Task<SpaceInvitationInfo?> HandleAsync(GetSpaceInvitationQuery query, CancellationToken cancellationToken)
    {
        var member = await store.FindMemberAsync(query.Space, query.Invitee, cancellationToken).ConfigureAwait(false);
        return member is { Status: SpaceMemberStatus.Invited, InvitedBy: { } invitedBy }
            ? new SpaceInvitationInfo(invitedBy)
            : null;
    }
}
