// SPDX-License-Identifier: Apache-2.0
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
    // #2650 (ADR-0016) — WHAT is followed, which is no longer necessarily WHO. A studio can be followed
    // without being an actor: followable ≠ actor. The ref is a REFERENCE, not an ownership marker, so this
    // aggregate stays IPlatformOwned — its ActorId is the FOLLOWER, and a follower is always a person.
    //
    // Stored as two scalars because a discriminator that lives only in C# is one the database cannot index,
    // and this pair IS the unique key. `Followed` is the domain's way of speaking about them as one thing.
    public FollowedKind FollowedKind { get; private set; }
    public Guid FollowedId { get; private set; }

    public FollowedRef Followed => new(FollowedKind, FollowedId);
    public DateTimeOffset EstablishedAt { get; private set; }

    // DEC-457 (#14021) — the edge came from a «Новини» switch that was on by default and the person did not touch; false = the person's own act.
    public bool LeftOn { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    private FollowEdge() { }

    private FollowEdge(FollowEdgeId id, PlatformActorId follower, FollowedRef followed, DateTimeOffset establishedAt, bool leftOn)
    {
        Id = id;
        FollowerId = follower;
        FollowedKind = followed.Kind;
        FollowedId = followed.Id;
        EstablishedAt = establishedAt;
        LeftOn = leftOn;
    }

    public static FollowEdge Open(PlatformActorId follower, FollowedRef followed, bool leftOn = false)
    {
        // Self-follow is only a question when both ends are PEOPLE. A studio is a place, and «you cannot be
        // your own place» is not a rule anyone needs — a tenant id and an actor id are different keyspaces
        // that happen to be Guids, so comparing them would be comparing nothing.
        if (followed.IsActor && follower.Value == followed.Id)
            throw new InvalidOperationException("follow.cannot_follow_self");

        var edge = new FollowEdge(FollowEdgeId.New(), follower, followed, DateTimeOffset.UtcNow, leftOn);
        edge._domainEvents.Add(new FollowEstablished(edge.Id, follower, followed, edge.EstablishedAt));
        return edge;
    }

    public static FollowEdge Open(PlatformActorId follower, PlatformActorId followed)
        => Open(follower, FollowedRef.ForActor(followed));

    // DEC-457 — an own act of following takes over an edge a switch left on; the reverse never happens.
    public void ConfirmByFollower() => LeftOn = false;

    // Follower removes their own outgoing follow.
    public void Sever()
    {
        _domainEvents.Add(new FollowSevered(Id, FollowerId, Followed, DateTimeOffset.UtcNow));
    }
}
