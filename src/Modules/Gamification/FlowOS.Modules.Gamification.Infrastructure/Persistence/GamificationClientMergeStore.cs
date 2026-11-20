// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class GamificationClientMergeStore : IGamificationClientMergeStore
{
    private readonly GamificationDbContext _db;

    public GamificationClientMergeStore(GamificationDbContext db) => _db = db;

    public async Task<IReadOnlyList<Achievement>> GetAchievementsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => await _db.Achievements
            .Where(a => a.TenantId == tenantId && a.SubjectKind == GamificationSubjectKind.Client && a.SubjectId == clientId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PointTransaction>> GetPointsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => await _db.PointTransactions
            .Where(p => p.TenantId == tenantId && p.SubjectKind == GamificationSubjectKind.Client && p.SubjectId == clientId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RewardGrant>> GetGrantsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => await _db.RewardGrants
            .Where(g => g.TenantId == tenantId && g.SubjectKind == GamificationSubjectKind.Client && g.SubjectId == clientId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AttendedVisit>> GetVisitsOfClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => await _db.AttendedVisits
            .Where(v => v.TenantId == tenantId && v.SubjectKind == GamificationSubjectKind.Client && v.SubjectId == clientId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
