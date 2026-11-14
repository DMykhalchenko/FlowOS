// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

public sealed class ZoomConnectionRepository : IZoomConnectionRepository
{
    private readonly IntegrationsDbContext _db;

    public ZoomConnectionRepository(IntegrationsDbContext db) => _db = db;

    public Task<ZoomConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.ZoomConnections.FirstOrDefaultAsync(c => c.ActorId == actorId, cancellationToken);

    public async Task RemoveByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var rows = await _db.ZoomConnections.Where(c => c.ActorId == actorId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _db.ZoomConnections.RemoveRange(rows);
    }

    public Task AddAsync(ZoomConnection connection, CancellationToken cancellationToken)
    {
        _db.ZoomConnections.Add(connection);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
