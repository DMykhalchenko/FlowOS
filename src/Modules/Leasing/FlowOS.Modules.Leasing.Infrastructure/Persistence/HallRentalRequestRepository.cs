// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HallRentalRequestRepository : IHallRentalRequestRepository
{
    private readonly LeasingDbContext _db;

    public HallRentalRequestRepository(LeasingDbContext db) => _db = db;

    public Task<HallRentalRequest?> FindAsync(TenantId landlordTenantId, HallRentalRequestId id, CancellationToken cancellationToken)
        => _db.HallRentalRequests.FirstOrDefaultAsync(r => r.Id == id && r.TenantId == landlordTenantId, cancellationToken);

    public async Task<IReadOnlyList<HallRentalRequest>> ListConfirmedOverlappingAsync(
        TenantId landlordTenantId, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc,
        HallRentalRequestId? excludeId, CancellationToken cancellationToken)
        => await _db.HallRentalRequests
            .Where(r => r.TenantId == landlordTenantId
                && r.HallId == hallId
                && r.Status == HallRentalStatus.Confirmed
                && r.WindowStartUtc < endUtc
                && r.WindowEndUtc > startUtc
                && (excludeId == null || r.Id != excludeId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HallRentalRequest>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => await _db.HallRentalRequests
            .Where(r => r.TenantId == landlordTenantId)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken);

    // Matches on the actor alone: a request's requester is a person, and the list crosses tenants on purpose.
    public async Task<IReadOnlyList<HallRentalRequest>> ListForRequesterAsync(PlatformActorId requesterActorId, CancellationToken cancellationToken)
        => await _db.HallRentalRequests
            .Where(r => r.RequesterActorId == requesterActorId)
            .OrderByDescending(r => r.RequestedAt)
            .ToListAsync(cancellationToken);

    public Task AddAsync(HallRentalRequest request, CancellationToken cancellationToken)
    {
        _db.HallRentalRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
