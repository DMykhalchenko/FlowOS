// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// DEC-457 (#14021) — the person stopped following this actor. A «Новини» switch left on does not follow them again;
// their own act of following does, and drops this row.
public sealed class FollowRefusal : IPlatformOwned
{
    public PlatformActorId ActorId => FollowerId;
    public PlatformActorId FollowerId { get; private set; }
    public PlatformActorId FollowedId { get; private set; }
    public DateTimeOffset RefusedAt { get; private set; }

    private FollowRefusal() { }

    public FollowRefusal(PlatformActorId follower, PlatformActorId followed, DateTimeOffset refusedAt)
    {
        FollowerId = follower;
        FollowedId = followed;
        RefusedAt = refusedAt;
    }
}
