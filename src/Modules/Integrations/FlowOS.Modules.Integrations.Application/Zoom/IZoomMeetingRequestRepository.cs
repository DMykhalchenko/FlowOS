// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public interface IZoomMeetingRequestRepository
{
    Task<ZoomMeetingRequest?> FindAsync(PlatformActorId actorId, Guid pendingSlotId, CancellationToken cancellationToken);

    // The request whose Zoom meeting this is, if FlowOS made it (Zoom meeting ids are unique across Zoom).
    Task<ZoomMeetingRequest?> FindByMeetingIdAsync(long meetingId, CancellationToken cancellationToken);

    Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(ZoomMeetingRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
