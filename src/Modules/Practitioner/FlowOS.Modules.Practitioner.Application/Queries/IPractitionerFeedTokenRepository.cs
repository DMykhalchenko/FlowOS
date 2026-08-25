// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Feeds;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerFeedTokenRepository
{
    Task<PractitionerFeedToken?> FindAsync(PlatformActorId actorId, FeedKind kind, CancellationToken cancellationToken);

    // TRC-ICAL-FEED-001 (#4405) — the practitioner-feed half of Task B: the public .ics endpoint has only
    // the opaque URL token, never the actor id. Unique per PractitionerFeedTokenConfiguration.
    Task<PractitionerFeedToken?> FindByValueAsync(FeedTokenValue tokenValue, CancellationToken cancellationToken);

    Task AddAsync(PractitionerFeedToken token, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
