// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Domain.Zoom;

namespace FlowOS.Modules.Integrations.Application.Zoom;

public interface IZoomConnectionRepository
{
    Task<ZoomConnection?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // GDPR erasure: the row itself goes, not only its tokens.
    Task RemoveByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(ZoomConnection connection, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
