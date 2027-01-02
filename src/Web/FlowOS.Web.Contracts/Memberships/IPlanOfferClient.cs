// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Memberships;

/// <summary>#14003 — buying a plan of a space for oneself or as a gift (#14033), for a screen that is not the site's page.</summary>
public interface IPlanOfferClient
{
    /// <summary>Null when there is no such space or it has no such plan.</summary>
    Task<PlanOfferDto?> GetAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a purchase that is paid at the space; an unfinished one is answered as it stands, so a repeated press buys once. Null as above.
    /// Throws the domain's own code when the plan is not sold, or is not sold this way.
    /// </summary>
    Task<PlanOfferDto?> BuyAtTheSpaceAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a purchase paid by card and answers where the card is taken; an unfinished payment is continued, never begun beside. Null as above.
    /// Throws the domain's own code when the plan is not sold, is not sold this way, or its payment cannot be opened.
    /// </summary>
    Task<PlanCheckoutDto?> PayByCardAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken);

    /// <summary>
    /// Opens a purchase of the plan as a gift together with its payment by card, which is finished on the site; an unfinished gift is answered as it stands, whatever the words,
    /// so a repeated press buys once. Null as above. Throws the domain's own code when the plan is not sold as a gift, the words are refused or the space takes no card.
    /// </summary>
    Task<PlanGiftDto?> BuyAsGiftAsync(PlatformActorId actor, string space, Guid planId, string recipientName, string? wish, CancellationToken cancellationToken);

    /// <summary>Where a gift the person bought stands. Null for a purchase of anybody else, of another plan, or not a gift.</summary>
    Task<PlanGiftDto?> GetGiftAsync(PlatformActorId actor, string space, Guid planId, Guid purchaseId, CancellationToken cancellationToken);
}
