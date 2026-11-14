// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

public sealed class ZoomParticipantEventRepository : IZoomParticipantEventRepository
{
    private readonly IntegrationsDbContext _db;

    public ZoomParticipantEventRepository(IntegrationsDbContext db) => _db = db;

    public async Task<bool> TryAddAsync(ZoomParticipantEvent participantEvent, CancellationToken cancellationToken)
    {
        if (await _db.ZoomParticipantEvents.AnyAsync(e => e.EventKey == participantEvent.EventKey, cancellationToken).ConfigureAwait(false))
            return false;

        _db.ZoomParticipantEvents.Add(participantEvent);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A repeat of the same delivery got past the check above and was stored first: this one is the duplicate.
            _db.Entry(participantEvent).State = EntityState.Detached;
            return false;
        }
    }

    public async Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var rows = await _db.ZoomParticipantEvents.Where(e => e.ActorId == actorId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _db.ZoomParticipantEvents.RemoveRange(rows);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
