// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class QuietHoursRepository : IQuietHoursRepository
{
    private readonly NotificationsDbContext _db;

    public QuietHoursRepository(NotificationsDbContext db) => _db = db;

    public Task<PlatformQuietHours?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.QuietHours.FirstOrDefaultAsync(q => q.ActorId == actorId, cancellationToken);

    public Task AddAsync(PlatformQuietHours quietHours, CancellationToken cancellationToken)
    {
        _db.QuietHours.Add(quietHours);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(PlatformQuietHours quietHours, CancellationToken cancellationToken)
    {
        _db.QuietHours.Remove(quietHours);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
