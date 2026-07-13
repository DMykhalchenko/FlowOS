using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class FollowEdgeTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Open_EstablishesEdgeAndEmitsEvent()
    {
        var follower = AnActor();
        var followed = AnActor();

        var edge = FollowEdge.Open(follower, followed);

        Assert.Equal(follower, edge.FollowerId);
        Assert.Equal(FollowedRef.ForActor(followed), edge.Followed);
        var evt = Assert.Single(edge.DomainEvents.OfType<FollowEstablished>());
        Assert.Equal(follower, evt.FollowerId);
        Assert.Equal(FollowedRef.ForActor(followed), evt.Followed);
        Assert.Equal(edge.Id, evt.EdgeId);
    }

    [Fact]
    public void Open_SelfFollow_Throws()
    {
        var actor = AnActor();
        var ex = Assert.Throws<InvalidOperationException>(() => FollowEdge.Open(actor, actor));
        Assert.Equal("follow.cannot_follow_self", ex.Message);
    }

    [Fact]
    public void Sever_EmitsFollowSevered()
    {
        var edge = FollowEdge.Open(AnActor(), AnActor());

        edge.Sever();

        var evt = Assert.Single(edge.DomainEvents.OfType<FollowSevered>());
        Assert.Equal(edge.FollowerId, evt.FollowerId);
        Assert.Equal(edge.Followed, evt.Followed);
    }

    [Fact]
    public void ActorId_EqualsFollowerId()
    {
        var follower = AnActor();
        var edge = FollowEdge.Open(follower, AnActor());

        Assert.Equal(follower, edge.ActorId);
    }

    // Follow is type-agnostic by design: any actor may follow any other actor (subject to the
    // self-follow guard). Unlike the trust-bearing teacher/student edges, no facet-typing exists.
    [Fact]
    public void Open_AnyActorPair_IsPermitted()
    {
        var a = AnActor();
        var b = AnActor();

        var forward = FollowEdge.Open(a, b);
        var reverse = FollowEdge.Open(b, a);

        Assert.Equal(a, forward.FollowerId);
        Assert.Equal(b, reverse.FollowerId);
    }
}
