// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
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

    // The PAYER's side of the same rows. Kind and Id are both matched: a TenantId and a PlatformActorId
    // are both Guids, so matching the value while ignoring the kind would let one subject read the
    // other's obligations on a collision the type system stopped expressing once they share a column.
    Task<IReadOnlyList<RentCharge>> ListForPayerAsync(RentPayer payer, CancellationToken cancellationToken);

    Task AddAsync(RentCharge charge, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
