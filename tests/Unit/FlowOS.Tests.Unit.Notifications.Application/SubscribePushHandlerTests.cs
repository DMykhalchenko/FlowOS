// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #7454 — one row per device (the endpoint is the key): a new device adds, the same device refreshes in place, and a device that moved to a
// different account is reassigned rather than duplicated.
public sealed class SubscribePushHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 19, 9, 0, 0, TimeSpan.Zero);
    private const string Endpoint = "https://push.example/ep-A";

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeRepo : IPushSubscriptionRepository
    {
        public readonly List<PushSubscription> Store = [];
        public int Saves { get; private set; }

        public Task<PushSubscription?> FindByEndpointAsync(string endpoint, CancellationToken ct)
            => Task.FromResult(Store.FirstOrDefault(s => s.Endpoint == endpoint));
        public Task<IReadOnlyList<PushSubscription>> GetByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<PushSubscription>>([.. Store.Where(s => s.ActorId == actorId)]);
        public Task AddAsync(PushSubscription s, CancellationToken ct) { Store.Add(s); return Task.CompletedTask; }
        public Task RemoveAsync(PushSubscription s, CancellationToken ct) { Store.Remove(s); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) { Saves++; return Task.CompletedTask; }
    }

    private readonly FakeRepo _repo = new();
    private SubscribePushHandler Handler() => new(_repo, new FixedClock(Now));

    [Fact]
    public async Task ANewDevice_IsAdded()
    {
        var actor = PlatformActorId.New();

        await Handler().HandleAsync(new SubscribePushCommand(actor, Endpoint, "p", "a", "iPhone"), CancellationToken.None);

        var sub = Assert.Single(_repo.Store);
        Assert.Equal(actor, sub.ActorId);
        Assert.Equal(Endpoint, sub.Endpoint);
    }

    [Fact]
    public async Task TheSameDeviceAndPerson_RefreshesInPlace_NoSecondRow()
    {
        var actor = PlatformActorId.New();
        await Handler().HandleAsync(new SubscribePushCommand(actor, Endpoint, "p1", "a1", "iPhone"), CancellationToken.None);

        await Handler().HandleAsync(new SubscribePushCommand(actor, Endpoint, "p2", "a2", "iPhone 15"), CancellationToken.None);

        var sub = Assert.Single(_repo.Store);
        Assert.Equal("p2", sub.P256dh);
        Assert.Equal("iPhone 15", sub.Device);
    }

    [Fact]
    public async Task TheSameDeviceDifferentPerson_IsReassigned_NotDuplicated()
    {
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        await Handler().HandleAsync(new SubscribePushCommand(first, Endpoint, "p1", "a1", "shared"), CancellationToken.None);

        await Handler().HandleAsync(new SubscribePushCommand(second, Endpoint, "p2", "a2", "shared"), CancellationToken.None);

        var sub = Assert.Single(_repo.Store);
        Assert.Equal(second, sub.ActorId);
        Assert.Equal("p2", sub.P256dh);
    }
}
