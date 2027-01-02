// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipPurchaseRepository
{
    Task<MembershipPurchase?> FindAsync(MembershipPurchaseId id, TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// #3741 — this client's most recent attempt at this plan, whatever its status. #14120 — their own and the ones
    /// they began as gifts are two histories: <paramref name="gift"/> picks one, so a newer gift never hides a purchase.
    ///
    /// <para>The purchase page needs it on a COLD load, where it holds no purchase id: a client who left
    /// mid-checkout must be handed their existing checkout back rather than the buy key, and the only way
    /// to find that attempt is by the three things the URL and the session do supply. Ordered by
    /// <c>RequestedAt</c> descending because stacking is permitted (#3732) — a client may hold several
    /// attempts at one plan, and the one that decides what the page shows is the newest.</para>
    /// </summary>
    Task<MembershipPurchase?> FindLatestForPlanAsync(
        TenantId tenantId, MembershipClientId clientId, MembershipPlanId planId, bool gift, CancellationToken cancellationToken);

    /// <summary>
    /// #8314 (D52-M4) — what the membership was SOLD for: the price of the completed purchase that issued it, in kopecks; null when it was issued by the
    /// studio (no purchase) or its purchase never completed. The extension sheet offers it as the default amount, since a membership holds no link to a plan.
    /// </summary>
    Task<long?> FindSalePriceKopecksAsync(TenantId tenantId, MembershipId membershipId, CancellationToken cancellationToken);

    /// <summary>#7486 — every purchase of one client of the space, whatever its status: the merge of two clients moves them all.</summary>
    Task<IReadOnlyList<MembershipPurchase>> FindAllByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken);

    /// <summary>D52-X39c — of these purchases, the gifts this person paid for, in ANY space; every other id answers nothing.</summary>
    Task<IReadOnlyList<MembershipPurchase>> GetGiftsOfBuyerAsync(PlatformActorId buyer, IReadOnlyCollection<MembershipPurchaseId> purchaseIds, CancellationToken cancellationToken);

    /// <summary>These purchases of this space; one of another space is not returned.</summary>
    Task<IReadOnlyList<MembershipPurchase>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<MembershipPurchaseId> ids, CancellationToken cancellationToken);

    // #11580 — the purchases of gifts the person paid for, in EVERY space: the account merge's read. Not for a screen.
    Task<IReadOnlyList<MembershipPurchase>> GetByGiftBuyerAsync(PlatformActorId buyer, CancellationToken cancellationToken);

    Task AddAsync(MembershipPurchase purchase, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
