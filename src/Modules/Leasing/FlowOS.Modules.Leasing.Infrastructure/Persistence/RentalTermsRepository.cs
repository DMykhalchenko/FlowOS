// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class RentalTermsRepository : IRentalTermsRepository
{
    private readonly LeasingDbContext _db;

    public RentalTermsRepository(LeasingDbContext db) => _db = db;

    public Task<RentalTerms?> FindExactAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken)
        => _db.RentalTerms.FirstOrDefaultAsync(
            t => t.TenantId == landlordTenantId && t.HallId == hallId, cancellationToken);

    public async Task<RentalTerms?> ResolveAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken)
    {
        var rows = await _db.RentalTerms
            .Where(t => t.TenantId == landlordTenantId && (t.HallId == null || t.HallId == hallId))
            .ToListAsync(cancellationToken);

        return rows.FirstOrDefault(t => t.HallId is not null) ?? rows.FirstOrDefault();
    }

    public async Task<IReadOnlyList<RentalTerms>> ListForTenantAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => await _db.RentalTerms.Where(t => t.TenantId == landlordTenantId).ToListAsync(cancellationToken);

    public Task AddAsync(RentalTerms terms, CancellationToken cancellationToken)
    {
        _db.RentalTerms.Add(terms);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
