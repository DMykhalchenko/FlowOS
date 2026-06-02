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

    public Task<IReadOnlyList<Achievement>> GetByClientAsync(TenantId tenantId, AchievementClientId clientId, CancellationToken cancellationToken)
        => _db.Achievements
              .Where(a => a.TenantId == tenantId && a.ClientId == clientId)
              .ToListAsync(cancellationToken)
              .ContinueWith(t => (IReadOnlyList<Achievement>)t.Result, TaskScheduler.Default);

    public Task AddAsync(Achievement achievement, CancellationToken cancellationToken)
    {
        _db.Achievements.Add(achievement);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
