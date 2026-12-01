// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class RewardRuleRepository : IRewardRuleRepository
{
    private readonly GamificationDbContext _db;

    public RewardRuleRepository(GamificationDbContext db) => _db = db;

    // Every read matches the owner's Kind AND Id: a studio's tenant Guid and a teacher's actor Guid may be equal (ADR-0019), and a
    // tenant-only or id-only filter would hand one the other's rules.
    public Task<RewardRule?> FindAsync(RewardOwner owner, RewardRuleId ruleId, CancellationToken cancellationToken)
        => _db.RewardRules.FirstOrDefaultAsync(
            r => r.OwnerKind == owner.Kind && r.OwnerId == owner.Id && r.Id == ruleId, cancellationToken);

    public async Task<IReadOnlyList<RewardRule>> GetByOwnerAsync(RewardOwner owner, bool includeInactive, CancellationToken cancellationToken)
        => await _db.RewardRules
            .Where(r => r.OwnerKind == owner.Kind && r.OwnerId == owner.Id && (includeInactive || r.IsActive))
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RewardRule>> GetForTriggerAsync(RewardOwner owner, RewardTrigger trigger, CancellationToken cancellationToken)
        => await _db.RewardRules
            .Where(r => r.OwnerKind == owner.Kind && r.OwnerId == owner.Id && r.Trigger == trigger)
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<int> CountActiveAsync(RewardOwner owner, CancellationToken cancellationToken)
        => _db.RewardRules.CountAsync(r => r.OwnerKind == owner.Kind && r.OwnerId == owner.Id && r.IsActive, cancellationToken);

    public async Task<int> CountIssuedAsync(RewardOwner owner, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var ruleIds = await _db.RewardRules
            .Where(r => r.OwnerKind == owner.Kind && r.OwnerId == owner.Id)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken);
        if (ruleIds.Count == 0)
            return 0;

        // One count per rule, no `Contains` over a converted nullable id: that translation only fails against PostgreSQL.
        var total = 0;
        foreach (var id in ruleIds)
        {
            RewardRuleId? named = id;
            total += await _db.RewardGrants.CountAsync(g => g.RuleId == named && g.GrantedAt >= from && g.GrantedAt < to, cancellationToken);
            var suffix = "@" + id.Value;
            total += await _db.PointTransactions.CountAsync(
                t => t.Delta > 0 && t.OccurredAt >= from && t.OccurredAt < to && t.Source.EndsWith(suffix), cancellationToken);
        }

        return total;
    }

    public async Task<IReadOnlyList<RewardRule>> GetOwnedByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.RewardRules
            .Where(r => r.OwnerKind == RewardOwnerKind.Practitioner && r.OwnerId == actorId.Value)
            .ToListAsync(cancellationToken);

    public Task AddAsync(RewardRule rule, CancellationToken cancellationToken)
    {
        _db.RewardRules.Add(rule);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
