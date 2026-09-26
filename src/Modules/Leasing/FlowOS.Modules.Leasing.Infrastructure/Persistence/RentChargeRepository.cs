// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class RentChargeRepository : IRentChargeRepository
{
    private readonly LeasingDbContext _db;

    public RentChargeRepository(LeasingDbContext db) => _db = db;

    public Task<RentCharge?> FindAsync(TenantId landlordTenantId, RentChargeId id, CancellationToken cancellationToken)
        => _db.RentCharges.FirstOrDefaultAsync(
            c => c.Id == id && c.TenantId == landlordTenantId, cancellationToken);

    public Task<RentCharge?> FindByOccurrenceAsync(TenantId landlordTenantId, string occurrenceRef, CancellationToken cancellationToken)
        => _db.RentCharges.FirstOrDefaultAsync(
            c => c.TenantId == landlordTenantId && c.OccurrenceRef == occurrenceRef, cancellationToken);

    public async Task<IReadOnlyList<RentCharge>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => await _db.RentCharges
            .Where(c => c.TenantId == landlordTenantId)
            .OrderByDescending(c => c.RecordedAt)
            .ToListAsync(cancellationToken);

    public Task<int> CountDueForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => _db.RentCharges
            .CountAsync(c => c.TenantId == landlordTenantId && c.Status == RentChargeStatus.Due, cancellationToken);

    public async Task<IReadOnlyList<RentCharge>> ListForLeaseAsync(
        TenantId landlordTenantId, HostLeaseId leaseId, CancellationToken cancellationToken)
        => await _db.RentCharges
            .Where(c => c.TenantId == landlordTenantId && c.LeaseId == leaseId)
            .ToListAsync(cancellationToken);

    // Both halves of Payer are compared, never Id alone — a TenantId and a PlatformActorId are both
    // Guids, and matching on the value while ignoring the Kind would let one subject read the other's
    // obligations.
    public async Task<IReadOnlyList<RentCharge>> ListForPayerAsync(RentPayer payer, CancellationToken cancellationToken)
        => await _db.RentCharges
            .Where(c => c.Payer.Kind == payer.Kind && c.Payer.Id == payer.Id)
            .OrderByDescending(c => c.RecordedAt)
            .ToListAsync(cancellationToken);

    public Task AddAsync(RentCharge charge, CancellationToken cancellationToken)
    {
        _db.RentCharges.Add(charge);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
