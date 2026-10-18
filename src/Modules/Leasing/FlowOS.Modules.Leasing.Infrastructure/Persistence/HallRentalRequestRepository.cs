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
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _ownedTransaction;

    public HallRentalRequestRepository(LeasingDbContext db) => _db = db;

    public async Task LockHallAsync(TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken)
    {
        if (!_db.Database.IsNpgsql())
            return;

        // The lock lives as long as a transaction, so one must exist: use the caller's, or open one that SaveChangesAsync commits.
        if (_db.Database.CurrentTransaction is null)
            _ownedTransaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var key = $"hall-rental:{landlordTenantId.Value}:{hallId}";
        await _db.Database
            .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken)
            .ConfigureAwait(false);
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
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (_ownedTransaction is not null)
        {
            await _ownedTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            await _ownedTransaction.DisposeAsync().ConfigureAwait(false);
            _ownedTransaction = null;
        }
    }
}
