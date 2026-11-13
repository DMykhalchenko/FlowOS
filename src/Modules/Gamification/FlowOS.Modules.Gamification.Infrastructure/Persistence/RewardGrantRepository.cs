// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class RewardGrantRepository : IRewardGrantRepository
{
    private readonly GamificationDbContext _db;

    public RewardGrantRepository(GamificationDbContext db) => _db = db;

    public Task<bool> ExistsBySourceAsync(TenantId? tenantId, GamificationSubject subject, string source, CancellationToken cancellationToken)
        => _db.RewardGrants.AnyAsync(
            g => g.TenantId == tenantId && g.SubjectKind == subject.Kind && g.SubjectId == subject.Id && g.Source == source, cancellationToken);

    public async Task<IReadOnlyList<RewardGrant>> GetRuleBadgesAsync(GamificationSubject subject, CancellationToken cancellationToken)
        => await _db.RewardGrants
            .AsNoTracking()
            .Where(g => g.SubjectKind == subject.Kind && g.SubjectId == subject.Id && g.RuleKind == RewardKind.Badge)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RewardGrant>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.RewardGrants
            .Where(g => g.SubjectKind == GamificationSubjectKind.PlatformActor && g.SubjectId == actorId.Value)
            .ToListAsync(cancellationToken);

    public Task AddAsync(RewardGrant grant, CancellationToken cancellationToken)
    {
        _db.RewardGrants.Add(grant);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => GamificationSave.SaveAsync(_db, cancellationToken);
}
