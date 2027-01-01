// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Memberships;

/// <summary>#14003 — buying a plan of a space for oneself, for a screen that is not the site's page. A card is paid on the site.</summary>
public interface IPlanOfferClient
{
    /// <summary>Null when there is no such space or it has no such plan.</summary>
    Task<PlanOfferDto?> GetAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a purchase that is paid at the space; an unfinished one is answered as it stands, so a repeated press buys once. Null as above.
    /// Throws the domain's own code when the plan is not sold, or is not sold this way.
    /// </summary>
    Task<PlanOfferDto?> BuyAtTheSpaceAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken);
}
