using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

// #2650 (ADR-0016) — replaces StudentStudioEdgeTests, because the aggregate it tested is gone.
//
// A studio is NOT an actor (owner, 2026-07-13: «актор — человек: учитель, ученик, хост»). But it CAN BE
// FOLLOWED: it is a thing you can point at. Following a studio and following a person are the SAME gesture on
// the SAME edge — one list, one count — differing only in what the ref points at.
public sealed class FollowStudioTests
{
    private static readonly PlatformActorId Follower = new(Guid.NewGuid());
    private static readonly TenantId Studio = new(Guid.NewGuid());

    [Fact]
    public void FollowingAStudio_IsTheSameEdgeAsFollowingAPerson()
    {
        var edge = FollowEdge.Open(Follower, FollowedRef.ForStudio(Studio));

        Assert.Equal(Follower, edge.FollowerId);
        Assert.Equal(FollowedKind.Studio, edge.FollowedKind);
        Assert.Equal(Studio.Value, edge.FollowedId);
        Assert.True(edge.Followed.IsStudio);
        Assert.Equal(Studio, edge.Followed.AsStudio);
    }

    [Fact]
    public void TheEdgeStaysPlatformOwned_AndItsActorIsTheFOLLOWER()
    {
        var edge = FollowEdge.Open(Follower, FollowedRef.ForStudio(Studio));

        // This is what keeps the constitutional invariant true (#2387): a platform-owned aggregate's ActorId is
        // a PERSON. The studio is a REFERENCE the edge points at, never the thing that owns it — which is why
        // the platform-scope guard's allowlist is now empty.
        Assert.Equal(Follower, edge.ActorId);
    }

    [Fact]
    public void FollowingAStudio_RaisesTheSameEvent_CarryingTheRef()
    {
        var edge = FollowEdge.Open(Follower, FollowedRef.ForStudio(Studio));

        var established = Assert.Single(edge.DomainEvents.OfType<FollowEstablished>());
        Assert.Equal(FollowedRef.ForStudio(Studio), established.Followed);
    }

    // Self-follow is a question only when both ends are PEOPLE. A tenant id and an actor id are different
    // keyspaces that merely happen to be Guids — comparing them would be comparing nothing.
    [Fact]
    public void AStudioWhoseGuidCollidesWithTheFollowers_IsNotASelfFollow()
    {
        var studioWithSameGuid = new TenantId(Follower.Value);

        var edge = FollowEdge.Open(Follower, FollowedRef.ForStudio(studioWithSameGuid));

        Assert.Equal(FollowedKind.Studio, edge.FollowedKind);
    }

    [Fact]
    public void APersonStillCannotFollowThemselves()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => FollowEdge.Open(Follower, FollowedRef.ForActor(Follower)));

        Assert.Equal("follow.cannot_follow_self", ex.Message);
    }

    [Fact]
    public void AStudioIsNotAnActor_AndAskingForItAsOneIsRefused()
    {
        var edge = FollowEdge.Open(Follower, FollowedRef.ForStudio(Studio));

        var ex = Assert.Throws<InvalidOperationException>(() => edge.Followed.AsActor);

        Assert.Equal("follow.followed_is_not_an_actor", ex.Message);
    }
}
