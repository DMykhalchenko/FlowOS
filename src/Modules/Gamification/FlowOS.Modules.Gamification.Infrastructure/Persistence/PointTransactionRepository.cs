// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class PointTransactionRepository : IPointTransactionRepository
{
    private readonly GamificationDbContext _db;
    public PointTransactionRepository(GamificationDbContext db) => _db = db;

    public Task<bool> ExistsBySourceAsync(TenantId tenantId, string source, CancellationToken cancellationToken)
        => _db.PointTransactions.AnyAsync(t => t.TenantId == tenantId && t.Source == source, cancellationToken);

    public async Task<int> GetBalanceAsync(TenantId tenantId, AchievementClientId clientId, CancellationToken cancellationToken)
        => await _db.PointTransactions
            .Where(t => t.TenantId == tenantId && t.ClientId == clientId)
            .SumAsync(t => t.Delta, cancellationToken);

    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(TenantId tenantId, int topN, CancellationToken cancellationToken)
    {
        var rows = await _db.PointTransactions
            .Where(t => t.TenantId == tenantId)
            .GroupBy(t => t.ClientId)
            .Select(g => new { g.Key, Points = g.Sum(x => x.Delta) })
            .OrderByDescending(x => x.Points)
            .Take(topN)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new LeaderboardEntryDto(r.Key.Value, r.Points)).ToList();
    }

    public Task AddAsync(PointTransaction transaction, CancellationToken cancellationToken)
    {
        _db.PointTransactions.Add(transaction);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
