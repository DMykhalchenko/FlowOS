// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Memberships;

/// <summary>Joining a shared membership by the link its owner sent (DEC-451, #13667). The code lets in whoever holds it, so it is never logged.</summary>
public interface IMembershipInviteClient
{
    Task<MembershipInviteSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken);

    Task<MembershipInviteSheet> AcceptAsync(string code, PlatformActorId actor, CancellationToken cancellationToken);
}
