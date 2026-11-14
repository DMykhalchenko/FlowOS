// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public interface IZoomParticipantEventRepository
{
    // Stores the event and saves, or returns false when an event with the same key is already stored — including a duplicate that raced this one past the existence check.
    Task<bool> TryAddAsync(ZoomParticipantEvent participantEvent, CancellationToken cancellationToken);

    Task RemoveAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
