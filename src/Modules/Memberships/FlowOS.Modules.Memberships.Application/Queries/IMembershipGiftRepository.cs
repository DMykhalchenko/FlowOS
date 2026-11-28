// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>Gifts of a space's plans (D52-X39, #11551). It shares the unit of work of the purchase repository: a gift is stored by the same save that completes the purchase that paid for it.</summary>
public interface IMembershipGiftRepository
{
    Task AddAsync(MembershipGift gift, CancellationToken cancellationToken);

    /// <summary>The gift a code opens, in ANY space (D52-X39a: the code is global and is the whole credential). Everything read after it is scoped by the gift's own tenant.</summary>
    Task<MembershipGift?> FindByCodeAsync(GiftCode code, CancellationToken cancellationToken);

    /// <summary>One gift of this space, or null.</summary>
    Task<MembershipGift?> FindAsync(TenantId tenantId, MembershipGiftId giftId, CancellationToken cancellationToken);

    /// <summary>The gift one purchase of this space paid for, or null while the money has not landed.</summary>
    Task<MembershipGift?> FindByPurchaseAsync(TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken);

    /// <summary>The gifts these purchases paid for, in whatever space. The caller has already proved the purchases are the reader's.</summary>
    Task<IReadOnlyList<MembershipGift>> GetByPurchasesAsync(IReadOnlyCollection<Guid> purchaseIds, CancellationToken cancellationToken);

    /// <summary>#11580 — the gifts the person bought or activated, in EVERY space: the account merge's read. Not for a screen.</summary>
    Task<IReadOnlyList<MembershipGift>> GetInvolvingActorAsync(PlatformActorId actor, CancellationToken cancellationToken);

    /// <summary>The gifts of this space still waiting to be activated at <paramref name="now"/> — stored Issued and not past their date —, the one that ends soonest first.</summary>
    Task<IReadOnlyList<MembershipGift>> GetUnactivatedAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The gifts of this space whose money went back at <paramref name="since"/> or later — stored Refunded —, the one returned last first.</summary>
    Task<IReadOnlyList<MembershipGift>> GetReturnedSinceAsync(TenantId tenantId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Gifts of EVERY space still stored as Issued whose date has passed at <paramref name="now"/>, the longest overdue first — the expiry sweep's read.</summary>
    Task<IReadOnlyList<MembershipGift>> GetIssuedPastDateAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    /// <summary>Saves one gift; false when another writer changed it first, leaving nothing of this attempt in the unit of work.</summary>
    Task<bool> TrySaveConcurrentlyAsync(MembershipGift gift, CancellationToken cancellationToken);
}
