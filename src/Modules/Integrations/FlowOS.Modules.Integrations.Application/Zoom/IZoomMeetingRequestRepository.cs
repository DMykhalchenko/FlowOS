// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public interface IZoomMeetingRequestRepository
{
    Task<ZoomMeetingRequest?> FindAsync(PlatformActorId actorId, Guid pendingSlotId, CancellationToken cancellationToken);

    Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(ZoomMeetingRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
