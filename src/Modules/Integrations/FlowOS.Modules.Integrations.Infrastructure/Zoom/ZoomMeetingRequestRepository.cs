// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.Zoom;

public sealed class ZoomMeetingRequestRepository : IZoomMeetingRequestRepository
{
    private readonly IntegrationsDbContext _db;

    public ZoomMeetingRequestRepository(IntegrationsDbContext db) => _db = db;

    public Task<ZoomMeetingRequest?> FindAsync(PlatformActorId actorId, Guid pendingSlotId, CancellationToken cancellationToken)
        => _db.ZoomMeetingRequests.FirstOrDefaultAsync(r => r.ActorId == actorId && r.PendingSlotId == pendingSlotId, cancellationToken);

    public Task<ZoomMeetingRequest?> FindByMeetingIdAsync(long meetingId, CancellationToken cancellationToken)
        => _db.ZoomMeetingRequests.FirstOrDefaultAsync(r => r.MeetingId == meetingId, cancellationToken);

    public async Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var rows = await _db.ZoomMeetingRequests.Where(r => r.ActorId == actorId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _db.ZoomMeetingRequests.RemoveRange(rows);
    }

    public Task AddAsync(ZoomMeetingRequest request, CancellationToken cancellationToken)
    {
        _db.ZoomMeetingRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
