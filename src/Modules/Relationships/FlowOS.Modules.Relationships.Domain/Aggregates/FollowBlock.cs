// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped, directed block edge: blocker → blocked (TRC-FOLLOW-001 §4). The safety valve for
// the one-sided follow model: the followed actor (blocker) suppresses a follower (blocked) so the
// follower stops receiving the blocker's Intents. Owned and lifted by the BLOCKER — never a mutation
// of the follower's FollowEdge, which the blocker does not own. Default is allow (block-to-stop).
public sealed class FollowBlock : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public FollowBlockId Id { get; private set; }
    public PlatformActorId ActorId => BlockerId;
    public PlatformActorId BlockerId { get; private set; }
    public PlatformActorId BlockedId { get; private set; }
    public DateTimeOffset EstablishedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private FollowBlock() { }

    private FollowBlock(FollowBlockId id, PlatformActorId blocker, PlatformActorId blocked, DateTimeOffset establishedAt)
    {
        Id = id;
        BlockerId = blocker;
        BlockedId = blocked;
        EstablishedAt = establishedAt;
    }

    // An actor cannot block themselves.
    public static FollowBlock Open(PlatformActorId blocker, PlatformActorId blocked)
    {
        if (blocker == blocked)
            throw new InvalidOperationException("follow.cannot_block_self");

        var block = new FollowBlock(FollowBlockId.New(), blocker, blocked, DateTimeOffset.UtcNow);
        block._domainEvents.Add(new FollowBlockEstablished(block.Id, blocker, blocked, block.EstablishedAt));
        return block;
    }

    // Blocker lifts their own block.
    public void Lift()
    {
        _domainEvents.Add(new FollowBlockLifted(Id, BlockerId, BlockedId, DateTimeOffset.UtcNow));
    }
}
