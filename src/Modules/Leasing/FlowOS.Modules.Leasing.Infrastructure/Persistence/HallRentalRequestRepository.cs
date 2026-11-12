// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class HallRentalRequestRepository : IHallRentalRequestRepository
{
    private readonly LeasingDbContext _db;
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _ownedTransaction;

    public HallRentalRequestRepository(LeasingDbContext db) => _db = db;

    public async Task LockHallAsync(TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken)
        => _ownedTransaction ??= await HallWindowLock.AcquireAsync(_db.Database, landlordTenantId, hallId, cancellationToken).ConfigureAwait(false);

    public async Task ReleaseHallLockAsync(CancellationToken cancellationToken)
    {
        var owned = _ownedTransaction;
        _ownedTransaction = null;
        if (owned is not null)
            await owned.DisposeAsync().ConfigureAwait(false); // an uncommitted transaction rolls back on dispose
    }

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

    public Task<HallRentalRequest?> FindActiveAsync(
        TenantId landlordTenantId, Guid hallId, PlatformActorId requesterActorId, DateTimeOffset startUtc, DateTimeOffset endUtc,
        CancellationToken cancellationToken)
        => _db.HallRentalRequests.FirstOrDefaultAsync(
            r => r.TenantId == landlordTenantId
                && r.HallId == hallId
                && r.RequesterActorId == requesterActorId
                && (r.Status == HallRentalStatus.Pending || r.Status == HallRentalStatus.Confirmed)
                && r.WindowStartUtc == startUtc
                && r.WindowEndUtc == endUtc,
            cancellationToken);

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

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (_ownedTransaction is not null)
            {
                await _ownedTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                await _ownedTransaction.DisposeAsync().ConfigureAwait(false);
                _ownedTransaction = null;
            }
        }
        catch
        {
            // A failed save must not leave the lock's transaction open on this scope's context (#10203).
            await ReleaseHallLockAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }
}
