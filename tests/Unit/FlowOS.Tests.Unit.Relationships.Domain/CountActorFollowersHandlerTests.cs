using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class CountActorFollowersHandlerTests
{
    [Fact]
    public async Task Count_ReturnsFollowersPerActorInOneRead()
    {
        var repo = new FakeEdgeRepository();
        var popular = PlatformActorId.New();
        var quiet = PlatformActorId.New();
        var follow = new FollowActorHandler(repo);
        await follow.HandleAsync(new FollowActorCommand(PlatformActorId.New(), popular), default);
        await follow.HandleAsync(new FollowActorCommand(PlatformActorId.New(), popular), default);
        await follow.HandleAsync(new FollowActorCommand(PlatformActorId.New(), quiet), default);

        var counts = await new CountActorFollowersHandler(repo)
            .HandleAsync(new CountActorFollowersQuery([popular, quiet]), default);

        Assert.Equal(2, counts[popular.Value]);
        Assert.Equal(1, counts[quiet.Value]);
    }

    [Fact]
    public async Task Count_OmitsAnActorNobodyFollows()
    {
        var repo = new FakeEdgeRepository();
        var unfollowed = PlatformActorId.New();

        var counts = await new CountActorFollowersHandler(repo)
            .HandleAsync(new CountActorFollowersQuery([unfollowed]), default);

        Assert.False(counts.ContainsKey(unfollowed.Value));
    }

    [Fact]
    public async Task Count_DoesNotCountStudioFollowsOrOtherActors()
    {
        var repo = new FakeEdgeRepository();
        var asked = PlatformActorId.New();
        var other = PlatformActorId.New();
        await new FollowActorHandler(repo).HandleAsync(new FollowActorCommand(PlatformActorId.New(), other), default);

        var counts = await new CountActorFollowersHandler(repo)
            .HandleAsync(new CountActorFollowersQuery([asked]), default);

        Assert.Empty(counts);
    }
}
