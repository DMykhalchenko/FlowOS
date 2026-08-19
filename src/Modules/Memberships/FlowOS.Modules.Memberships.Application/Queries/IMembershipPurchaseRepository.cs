// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public interface IMembershipPurchaseRepository
{
    Task<MembershipPurchase?> FindAsync(MembershipPurchaseId id, TenantId tenantId, CancellationToken cancellationToken);

    /// <summary>
    /// #3741 — this client's most recent attempt at this plan, whatever its status.
    ///
    /// <para>The purchase page needs it on a COLD load, where it holds no purchase id: a client who left
    /// mid-checkout must be handed their existing checkout back rather than the buy key, and the only way
    /// to find that attempt is by the three things the URL and the session do supply. Ordered by
    /// <c>RequestedAt</c> descending because stacking is permitted (#3732) — a client may hold several
    /// attempts at one plan, and the one that decides what the page shows is the newest.</para>
    /// </summary>
    Task<MembershipPurchase?> FindLatestForPlanAsync(
        TenantId tenantId, MembershipClientId clientId, MembershipPlanId planId, CancellationToken cancellationToken);

    Task AddAsync(MembershipPurchase purchase, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
