// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Leasing.Infrastructure.Persistence;

public sealed class RentalTermsRepository : IRentalTermsRepository
{
    private readonly LeasingDbContext _db;
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _ownedTransaction;

    public RentalTermsRepository(LeasingDbContext db) => _db = db;

    public async Task LockStudioAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        if (!_db.Database.IsNpgsql())
            return;

        // The lock lives as long as a transaction, so one must exist: use the caller's, or open one that SaveChangesAsync commits.
        if (_db.Database.CurrentTransaction is null)
            _ownedTransaction = await _db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var key = $"rentable-halls:{landlordTenantId.Value}";
        await _db.Database
            .ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<RentalTerms?> FindExactAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken)
        => _db.RentalTerms.FirstOrDefaultAsync(
            t => t.TenantId == landlordTenantId && t.HallId == hallId, cancellationToken);

    public async Task<RentalTerms?> ResolveAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken)
    {
        var rows = await _db.RentalTerms
            .Where(t => t.TenantId == landlordTenantId && (t.HallId == null || t.HallId == hallId))
            .ToListAsync(cancellationToken);

        // DEC-381 — the hall's prices over the studio's rules; a hall with no row follows the studio's row whole, and a studio with no row of its own yet (data from before the
        // rules moved) is read from the hall row as it stands.
        var hall = rows.FirstOrDefault(t => t.HallId is not null);
        var studio = rows.FirstOrDefault(t => t.HallId is null);

        if (hall is not null)
            return studio is not null ? RentalTerms.Compose(studio, hall) : hall;

        // No row of its own: the studio's rules and prices, and not for rent (a studio's row never makes a hall rentable). Asked for no hall at all, the studio's row itself.
        return studio is not null && hallId is not null ? RentalTerms.ForAHallWithoutARow(studio) : studio;
    }

    public async Task<IReadOnlyList<RentalTerms>> ListForTenantAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
        => await _db.RentalTerms.Where(t => t.TenantId == landlordTenantId).ToListAsync(cancellationToken);

    public Task AddAsync(RentalTerms terms, CancellationToken cancellationToken)
    {
        _db.RentalTerms.Add(terms);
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
