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

    // Every row of one studio (its default and its per-hall rows) — what the rentable-halls quota counts over.
    Task<IReadOnlyList<RentalTerms>> ListForTenantAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    Task AddAsync(RentalTerms terms, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
