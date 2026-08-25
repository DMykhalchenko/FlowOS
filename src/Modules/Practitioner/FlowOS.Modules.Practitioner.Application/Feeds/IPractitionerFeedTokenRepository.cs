// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Feeds;

namespace FlowOS.Modules.Practitioner.Application.Feeds;

public interface IPractitionerFeedTokenRepository
{
    Task<PractitionerFeedToken?> FindAsync(PlatformActorId actorId, FeedKind kind, CancellationToken cancellationToken);
    Task AddAsync(PractitionerFeedToken token, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
