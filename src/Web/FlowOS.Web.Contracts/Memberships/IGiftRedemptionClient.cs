// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Memberships;

/// <summary>Everything `/gift/{Code}` reads or does. The code opens the gift for whoever holds it, so nothing here ever logs it.</summary>
public interface IGiftRedemptionClient
{
    Task<GiftSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken);

    /// <summary>
    /// «Активувати»: the recipient's client record in the space (made as a membership purchase makes one) and the membership, once per gift. Answers with the state the gift is in afterwards;
    /// throws only for an unexpected failure, which leaves the gift as it was.
    /// </summary>
    Task<GiftSheet> ActivateAsync(string code, PlatformActorId recipient, CancellationToken cancellationToken);
}
