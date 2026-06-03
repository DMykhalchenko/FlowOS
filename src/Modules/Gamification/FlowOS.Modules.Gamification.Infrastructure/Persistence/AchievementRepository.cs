using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Gamification.Infrastructure.Persistence;

public sealed class AchievementRepository : IAchievementRepository
{
    private readonly GamificationDbContext _db;
    public AchievementRepository(GamificationDbContext db) => _db = db;

    public Task<Achievement?> FindAsync(TenantId tenantId, AchievementClientId clientId, AchievementType type, CancellationToken cancellationToken)
        => _db.Achievements.FirstOrDefaultAsync(a => a.TenantId == tenantId && a.ClientId == clientId && a.Type == type, cancellationToken);

    public async Task<IReadOnlyList<Achievement>> GetByClientAsync(TenantId tenantId, AchievementClientId clientId, int skip, int take, CancellationToken cancellationToken)
        => await _db.Achievements.Where(a => a.TenantId == tenantId && a.ClientId == clientId).OrderBy(a => a.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public Task<int> CountByClientAsync(TenantId tenantId, AchievementClientId clientId, CancellationToken cancellationToken)
        => _db.Achievements.CountAsync(a => a.TenantId == tenantId && a.ClientId == clientId, cancellationToken);

    public Task AddAsync(Achievement achievement, CancellationToken cancellationToken)
    {
        _db.Achievements.Add(achievement);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
