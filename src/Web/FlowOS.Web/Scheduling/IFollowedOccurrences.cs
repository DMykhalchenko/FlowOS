// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — the public occurrences of the people and spaces a person follows (22m): one query over the follow edges, never a row per
// follower. A follow gives the public view only, so what comes back is what the public discovery already shows (a closed or private class, a
// blocked follower, are not in it).
public interface IFollowedOccurrences
{
    Task<IReadOnlyList<FollowedOccurrence>> ListAsync(PlatformActorId follower, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
}

public sealed record FollowedOccurrence(Guid SlotId, DateTimeOffset StartUtc);
