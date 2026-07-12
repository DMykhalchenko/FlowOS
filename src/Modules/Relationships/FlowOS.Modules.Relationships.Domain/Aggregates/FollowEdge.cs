using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// Platform-scoped, type-agnostic directed edge: follower → followed (TRC-FOLLOW-001).
// The follower is the source actor and owns this edge (only they may sever it).
// A one-sided visibility subscription to the followed actor's public Intents — it grants
// no delivery channel and caches no contact data (Article II). Edge ≠ ledger.
public sealed class FollowEdge : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public FollowEdgeId Id { get; private set; }
    public PlatformActorId ActorId => FollowerId;
    public PlatformActorId FollowerId { get; private set; }
    public PlatformActorId FollowedId { get; private set; }
    public DateTimeOffset EstablishedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private FollowEdge() { }

    private FollowEdge(FollowEdgeId id, PlatformActorId follower, PlatformActorId followed, DateTimeOffset establishedAt)
    {
        Id = id;
        FollowerId = follower;
        FollowedId = followed;
        EstablishedAt = establishedAt;
    }

    // An actor cannot follow themselves.
    public static FollowEdge Open(PlatformActorId follower, PlatformActorId followed)
    {
        if (follower == followed)
            throw new InvalidOperationException("follow.cannot_follow_self");

        var edge = new FollowEdge(FollowEdgeId.New(), follower, followed, DateTimeOffset.UtcNow);
        edge._domainEvents.Add(new FollowEstablished(edge.Id, follower, followed, edge.EstablishedAt));
        return edge;
    }

    // Follower removes their own outgoing follow.
    public void Sever()
    {
        _domainEvents.Add(new FollowSevered(Id, FollowerId, FollowedId, DateTimeOffset.UtcNow));
    }
}
