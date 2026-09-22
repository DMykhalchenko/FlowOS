// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Outbox;

// #5987 — the operator-facing answer to "who would a requeue re-invoke, and is that safe".
public sealed class OutboxRequeueSafetyRegistryTests
{
    private sealed class SafeHandler : IOutboxEventHandler
    {
        public string EventType => "Some.Event";
        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [RequeueUnsafe("re-sends an already-terminal notification")]
    private sealed class UnsafeHandler : IOutboxEventHandler
    {
        public string EventType => "Other.Event";
        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public void AnEventTypeWithOnlySafeSubscribers_IsSafeToRequeue()
    {
        var registry = new OutboxRequeueSafetyRegistry([new SafeHandler()]);

        Assert.True(registry.IsSafeToRequeue("Some.Event"));
    }

    [Fact]
    public void AnEventTypeWithAnUnsafeSubscriber_IsNotSafeToRequeue()
    {
        var registry = new OutboxRequeueSafetyRegistry([new UnsafeHandler()]);

        Assert.False(registry.IsSafeToRequeue("Other.Event"));
    }

    [Fact]
    public void AnEventTypeWithNoSubscribers_IsSafeToRequeue()
    {
        var registry = new OutboxRequeueSafetyRegistry([new SafeHandler()]);

        Assert.True(registry.IsSafeToRequeue("Nobody.Subscribes"));
    }

    [Fact]
    public void SubscribersFor_ReturnsTheHandlerTypeNames()
    {
        var registry = new OutboxRequeueSafetyRegistry([new SafeHandler(), new UnsafeHandler()]);

        Assert.Equal(["SafeHandler"], registry.SubscribersFor("Some.Event"));
        Assert.Equal(["UnsafeHandler"], registry.SubscribersFor("Other.Event"));
        Assert.Empty(registry.SubscribersFor("Nobody.Subscribes"));
    }
}
