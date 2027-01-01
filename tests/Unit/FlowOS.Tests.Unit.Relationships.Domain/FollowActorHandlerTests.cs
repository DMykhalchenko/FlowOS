using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class FollowActorHandlerTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public async Task Follow_EstablishesEdgeAndSaves()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();

        await new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(follower, followed), default);

        var edge = Assert.Single(repo.FollowEdges);
        Assert.Equal(follower, edge.FollowerId);
        Assert.Equal(FollowedRef.ForActor(followed), edge.Followed);
        Assert.Equal(1, repo.SaveChangesCallCount);
    }

    [Fact]
    public async Task Follow_IsIdempotentOnRepeat()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        var handler = new FollowActorHandler(repo);

        await handler.HandleAsync(new FollowActorCommand(follower, followed), default);
        await handler.HandleAsync(new FollowActorCommand(follower, followed), default);

        Assert.Single(repo.FollowEdges);
        Assert.Equal(1, repo.SaveChangesCallCount);
    }

    [Theory]
    [InlineData(true, false, false, 2)]
    [InlineData(true, true, true, 1)]
    [InlineData(false, true, false, 1)]
    public async Task ARepeatedFollow_TurnsALeftOnEdgeIntoAnOwnAct_AndNeverTheReverse(bool first, bool second, bool leftOn, int saves)
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        var handler = new FollowActorHandler(repo);

        await handler.HandleAsync(new FollowActorCommand(follower, followed, LeftOn: first), default);
        await handler.HandleAsync(new FollowActorCommand(follower, followed, LeftOn: second), default);

        Assert.Equal(leftOn, Assert.Single(repo.FollowEdges).LeftOn);
        Assert.Equal(saves, repo.SaveChangesCallCount);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task AfterAnUnfollow_OnlyThePersonsOwnActFollowsAgain(bool leftOn, bool followed)
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var teacher = AnActor();
        var handler = new FollowActorHandler(repo);
        await handler.HandleAsync(new FollowActorCommand(follower, teacher, LeftOn: true), default);
        await new UnfollowActorHandler(repo, TimeProvider.System).HandleAsync(new UnfollowActorCommand(follower, teacher), default);

        await handler.HandleAsync(new FollowActorCommand(follower, teacher, LeftOn: leftOn), default);

        Assert.Equal(followed ? 1 : 0, repo.FollowEdges.Count);
        Assert.Equal(followed ? 0 : 1, repo.FollowRefusals.Count);
    }

    [Fact]
    public async Task UnfollowingSomeoneNeverFollowed_KeepsNoRefusal()
    {
        var repo = new FakeEdgeRepository();

        await new UnfollowActorHandler(repo, TimeProvider.System).HandleAsync(new UnfollowActorCommand(AnActor(), AnActor()), default);

        Assert.Empty(repo.FollowRefusals);
    }

    [Fact]
    public async Task Follow_Self_Throws()
    {
        var repo = new FakeEdgeRepository();
        var actor = AnActor();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(actor, actor), default));
        Assert.Equal("follow.cannot_follow_self", ex.Message);
        Assert.Empty(repo.FollowEdges);
    }

    [Fact]
    public async Task Unfollow_SeversExistingEdge()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        await new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(follower, followed), default);

        await new UnfollowActorHandler(repo, TimeProvider.System).HandleAsync(new UnfollowActorCommand(follower, followed), default);

        Assert.Empty(repo.FollowEdges);
    }

    [Fact]
    public async Task Unfollow_WhenNotFollowing_IsNoOp()
    {
        var repo = new FakeEdgeRepository();

        await new UnfollowActorHandler(repo, TimeProvider.System).HandleAsync(new UnfollowActorCommand(AnActor(), AnActor()), default);

        Assert.Empty(repo.FollowEdges);
        Assert.Equal(0, repo.SaveChangesCallCount);
    }

    [Fact]
    public async Task GetFollowedActors_ReturnsFollowedIds()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var a = AnActor();
        var b = AnActor();
        var handler = new FollowActorHandler(repo);
        await handler.HandleAsync(new FollowActorCommand(follower, a), default);
        await handler.HandleAsync(new FollowActorCommand(follower, b), default);

        var followed = await new GetFollowedActorsHandler(repo).HandleAsync(new GetFollowedActorsQuery(follower), default);

        Assert.Equal(2, followed.Count);
        Assert.Contains(a, followed);
        Assert.Contains(b, followed);
    }

    [Fact]
    public async Task Follow_WhenFollowedHasBlockedFollower_Throws()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        await new BlockFollowerHandler(repo).HandleAsync(new BlockFollowerCommand(followed, follower), default);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(follower, followed), default));

        Assert.Equal("follow.blocked", ex.Message);
        Assert.Empty(repo.FollowEdges);
    }

    [Fact]
    public async Task Follow_AfterUnblock_Succeeds()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        await new BlockFollowerHandler(repo).HandleAsync(new BlockFollowerCommand(followed, follower), default);
        await new UnblockFollowerHandler(repo).HandleAsync(new UnblockFollowerCommand(followed, follower), default);

        await new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(follower, followed), default);

        Assert.Single(repo.FollowEdges);
    }

    [Fact]
    public async Task GetFollowers_ReturnsFollowerIds()
    {
        var repo = new FakeEdgeRepository();
        var followed = AnActor();
        var a = AnActor();
        var b = AnActor();
        var handler = new FollowActorHandler(repo);
        await handler.HandleAsync(new FollowActorCommand(a, followed), default);
        await handler.HandleAsync(new FollowActorCommand(b, followed), default);

        var followers = await new GetFollowersHandler(repo).HandleAsync(new GetFollowersQuery(followed), default);

        Assert.Equal(2, followers.Count);
        Assert.Contains(a, followers);
        Assert.Contains(b, followers);
    }

    [Fact]
    public async Task GetFollowers_IncludesBlockedFollower_SoTheSurfaceCanUnblock()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        await new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(follower, followed), default);
        await new BlockFollowerHandler(repo).HandleAsync(new BlockFollowerCommand(followed, follower), default);

        var followers = await new GetFollowersHandler(repo).HandleAsync(new GetFollowersQuery(followed), default);

        Assert.Contains(follower, followers);
    }

    [Fact]
    public async Task IsFollowing_ReflectsEdgeState()
    {
        var repo = new FakeEdgeRepository();
        var follower = AnActor();
        var followed = AnActor();
        var isFollowing = new IsFollowingHandler(repo);

        Assert.False(await isFollowing.HandleAsync(new IsFollowingQuery(follower, followed), default));

        await new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(follower, followed), default);

        Assert.True(await isFollowing.HandleAsync(new IsFollowingQuery(follower, followed), default));
    }
}
