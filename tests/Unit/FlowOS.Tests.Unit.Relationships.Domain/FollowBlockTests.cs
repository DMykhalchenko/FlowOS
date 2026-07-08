using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Relationships.Domain;

public sealed class FollowBlockTests
{
    private static PlatformActorId AnActor() => PlatformActorId.New();

    [Fact]
    public void Open_EstablishesBlockAndEmitsEvent()
    {
        var blocker = AnActor();
        var blocked = AnActor();

        var block = FollowBlock.Open(blocker, blocked);

        Assert.Equal(blocker, block.BlockerId);
        Assert.Equal(blocked, block.BlockedId);
        Assert.Equal(blocker, block.ActorId);
        var evt = Assert.Single(block.DomainEvents.OfType<FollowBlockEstablished>());
        Assert.Equal(blocker, evt.BlockerId);
        Assert.Equal(blocked, evt.BlockedId);
    }

    [Fact]
    public void Open_SelfBlock_Throws()
    {
        var actor = AnActor();
        var ex = Assert.Throws<InvalidOperationException>(() => FollowBlock.Open(actor, actor));
        Assert.Equal("follow.cannot_block_self", ex.Message);
    }

    [Fact]
    public void Lift_EmitsFollowBlockLifted()
    {
        var block = FollowBlock.Open(AnActor(), AnActor());

        block.Lift();

        Assert.Single(block.DomainEvents.OfType<FollowBlockLifted>());
    }

    [Fact]
    public async Task Block_IsIdempotentOnRepeat()
    {
        var repo = new FakeEdgeRepository();
        var blocker = AnActor();
        var blocked = AnActor();
        var handler = new BlockFollowerHandler(repo);

        await handler.HandleAsync(new BlockFollowerCommand(blocker, blocked), default);
        await handler.HandleAsync(new BlockFollowerCommand(blocker, blocked), default);

        Assert.Single(repo.FollowBlocks);
        Assert.Equal(1, repo.SaveChangesCallCount);
    }

    [Fact]
    public async Task Unblock_RemovesBlock_AndIsIdempotentWhenAbsent()
    {
        var repo = new FakeEdgeRepository();
        var blocker = AnActor();
        var blocked = AnActor();

        // no-op when absent
        await new UnblockFollowerHandler(repo).HandleAsync(new UnblockFollowerCommand(blocker, blocked), default);
        Assert.Equal(0, repo.SaveChangesCallCount);

        await new BlockFollowerHandler(repo).HandleAsync(new BlockFollowerCommand(blocker, blocked), default);
        await new UnblockFollowerHandler(repo).HandleAsync(new UnblockFollowerCommand(blocker, blocked), default);

        Assert.Empty(repo.FollowBlocks);
    }

    [Fact]
    public async Task GetActorsBlocking_ReturnsBlockers()
    {
        var repo = new FakeEdgeRepository();
        var blocked = AnActor();
        var blockerA = AnActor();
        var blockerB = AnActor();
        await new BlockFollowerHandler(repo).HandleAsync(new BlockFollowerCommand(blockerA, blocked), default);
        await new BlockFollowerHandler(repo).HandleAsync(new BlockFollowerCommand(blockerB, blocked), default);

        var blockers = await repo.GetActorsBlockingAsync(blocked, default);

        Assert.Equal(2, blockers.Count);
        Assert.Contains(blockerA, blockers);
        Assert.Contains(blockerB, blockers);
    }
}
