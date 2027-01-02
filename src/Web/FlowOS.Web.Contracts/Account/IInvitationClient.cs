// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Account;

/// <summary>An invitation by its link, for a person who is signed in (#14077). The token lets in whoever holds it, so it is never logged.</summary>
public interface IInvitationClient
{
    Task<InvitationLanding> ReadAsync(string token, CancellationToken cancellationToken);

    /// <summary>Accepts for the person; a link that no longer opens is answered with its reason, a refusal throws its domain code.</summary>
    Task<InvitationLanding> AcceptAsync(string token, PlatformActorId person, CancellationToken cancellationToken);
}
