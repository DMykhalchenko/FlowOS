// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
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

    public Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken)
        => _db.PointTransactions.AnyAsync(
            t => t.TenantId == tenantId && t.SubjectKind == subject.Kind && t.SubjectId == subject.Id && t.Source == source, cancellationToken);

    public async Task<int> GetBalanceAsync(TenantId? tenantId, GamificationSubject subject, CancellationToken cancellationToken)
        => await _db.PointTransactions
            .Where(t => t.TenantId == tenantId && t.SubjectKind == subject.Kind && t.SubjectId == subject.Id)
            .SumAsync(t => t.Delta, cancellationToken);

    public async Task<IReadOnlyList<PointTransaction>> GetBySourcePrefixesAsync(
        TenantId? tenantId, GamificationSubject subject, IReadOnlyList<string> prefixes, CancellationToken cancellationToken)
    {
        // One query per prefix: a prefix list does not translate into one LIKE, and an enrollment has three.
        var found = new Dictionary<PointTransactionId, PointTransaction>();
        foreach (var prefix in prefixes)
        {
            var rows = await _db.PointTransactions
                .Where(t => t.TenantId == tenantId && t.SubjectKind == subject.Kind && t.SubjectId == subject.Id
                    && t.Source.StartsWith(prefix))
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
                found[row.Id] = row;
        }

        return found.Values.ToList();
    }

    public async Task<IReadOnlyList<PointTransaction>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PointTransactions
            .Where(t => t.SubjectKind == GamificationSubjectKind.PlatformActor && t.SubjectId == actorId.Value)
            .ToListAsync(cancellationToken);

    // The studio's own leaderboard: a tenant filter that is never null, so a teacher's (tenant-less) rows are
    // not in it, and only client subjects are ranked.
    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(TenantId tenantId, int topN, CancellationToken cancellationToken)
    {
        var rows = await _db.PointTransactions
            .Where(t => t.TenantId == tenantId && t.SubjectKind == GamificationSubjectKind.Client)
            .GroupBy(t => t.SubjectId)
            .Select(g => new { ClientId = g.Key, Points = g.Sum(x => x.Delta) })
            .OrderByDescending(x => x.Points)
            .Take(topN)
            .ToListAsync(cancellationToken);

        return rows.Select(r => new LeaderboardEntryDto(r.ClientId, r.Points)).ToList();
    }

    public Task AddAsync(PointTransaction transaction, CancellationToken cancellationToken)
    {
        _db.PointTransactions.Add(transaction);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => GamificationSave.SaveAsync(_db, cancellationToken);
}
