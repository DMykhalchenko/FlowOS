// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Queries;

public interface IRentChargeRepository
{
    Task<RentCharge?> FindAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken);

    // The idempotency key: one charge per rented occurrence (DEC-096). The database holds the same rule
    // as a unique index — this read is what turns a duplicate raise into a no-op instead of a crash.
    Task<RentCharge?> FindByOccurrenceAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken);

    // The LANDLORD's receivables — what this studio is owed, newest first.
    Task<IReadOnlyList<RentCharge>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    // The landlord's list for «Оплати → Оренда»: the filtered, paged rows and the two figures (see ListRentChargesForLandlordQuery). The month
    // arrives already turned into a UTC window [fromUtc, toUtc) in the studio's zone, so the repository does no zone arithmetic.
    Task<RentChargeListPage> QueryForLandlordAsync(
        TenantId landlordTenantId,
        RentChargeStatus? status,
        DateTimeOffset? monthFromUtc,
        DateTimeOffset? monthToUtc,
        int skip,
        int take,
        CancellationToken cancellationToken);

    // #7462 (DEC-268, D25-O4) — what the landlord was paid in rent in [fromUtc, toUtc): Settled charges only, by the moment they were settled. A Due, Waived or Cancelled charge is no money received.
    // A default member, so the test doubles of this interface need no change; RentChargeRepository overrides it with the real sum.
    Task<long> SumSettledForLandlordInWindowAsync(TenantId landlordTenantId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    // #6315 — every charge raised under ONE lease, for the lease sheet's «use» block. Scoped by the
    // landlord's tenant as well as the lease id: a lease id alone is a Guid a caller supplies, and the
    // tenant is what keeps one studio from reading another's receivables by guessing one.
    Task<IReadOnlyList<RentCharge>> ListForLeaseAsync(TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken);

    // The PAYER's side of the same rows. Kind and Id are both matched: a TenantId and a PlatformActorId
    // are both Guids, so matching the value while ignoring the kind would let one subject read the
    // other's obligations on a collision the type system stopped expressing once they share a column.
    Task<IReadOnlyList<RentCharge>> ListForPayerAsync(RentPayer payer, CancellationToken cancellationToken);

    Task AddAsync(RentCharge charge, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
