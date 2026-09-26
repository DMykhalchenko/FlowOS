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

    // #5952 — the rent half of the «Оплати» ring badge: charges this studio is still owed. `Due` is the
    // whole predicate, and there is deliberately no «overdue» narrowing: overdue is a READING of Due
    // plus the clock rather than a stored fact (DEC-096), so a count that tried to apply it would be
    // inventing a state the module refuses to store. Settled, Waived and Cancelled are all answered.
    Task<int> CountDueForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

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
