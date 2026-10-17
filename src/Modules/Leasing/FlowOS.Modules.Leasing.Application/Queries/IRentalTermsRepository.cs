// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Queries;

public interface IRentalTermsRepository
{
    // The row for exactly this (landlord, hall); a null hall is the studio's default row.
    Task<RentalTerms?> FindExactAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken);

    // The terms that APPLY to a hall: its own row if it has one, otherwise the studio's default, otherwise
    // null (the studio never set any). A null hall resolves to the default row only.
    Task<RentalTerms?> ResolveAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken);

    // Serialises the decisions that change WHICH halls of one studio are for rent. «The studio's rentable halls stay within its plan» is a
    // count read from a snapshot followed by a write, and two decisions made at the same moment about two DIFFERENT halls would each see the
    // same count and each pass. Call this BEFORE reading the plan's limit and the studio's rows: it opens the unit of work if there is none
    // and takes a transaction-scoped lock on the studio, held until SaveChangesAsync commits, so the second decision waits and then sees the
    // first. A provider with no such lock (the in-memory fakes) makes it a no-op.
    Task LockStudioAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    // Every row of one studio (its default and its per-hall rows) — what the rentable-halls quota counts over.
    Task<IReadOnlyList<RentalTerms>> ListForTenantAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    Task AddAsync(RentalTerms terms, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
