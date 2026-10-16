using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.LiveSignals;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7452 (A3, ADR-0026) — the in-process broker. Synchronous where the code is, and no mocks: the broker is a
// plain object. The properties that matter are the ones a screen depends on: who hears what, that a broken screen
// does not break the others, that a disposed screen is never called, and that a signal carries no data.
public sealed class LiveSignalBrokerTests
{
    private static readonly LiveSignalScope Olena = LiveSignalScope.ForActor(new PlatformActorId(Guid.Parse("11111111-1111-1111-1111-111111111111")));
    private static readonly LiveSignalScope Taras = LiveSignalScope.ForActor(new PlatformActorId(Guid.Parse("22222222-2222-2222-2222-222222222222")));

    private static LiveSignalBroker NewBroker() => new(NullLogger<LiveSignalBroker>.Instance);

    private static LiveSignal Inbox() => new(LiveSignalKind.InboxChanged, Guid.NewGuid());

    [Fact]
    public async Task ASignal_ReachesOnlyTheSubscribersOfItsOwnScope()
    {
        var broker = NewBroker();
        var olena = new List<LiveSignal>();
        var taras = new List<LiveSignal>();
        using var _ = broker.Subscribe(Olena, s => { olena.Add(s); return Task.CompletedTask; });
        using var __ = broker.Subscribe(Taras, s => { taras.Add(s); return Task.CompletedTask; });
        var signal = Inbox();

        await broker.PublishAsync(Olena, signal, CancellationToken.None);

        Assert.Equal([signal], olena);
        Assert.Empty(taras);
    }

    // An actor id and a tenant id that happen to be the same Guid must never cross: the kind is part of the scope.
    [Fact]
    public async Task AnActorAndATenantWithTheSameId_AreDifferentScopes()
    {
        var broker = NewBroker();
        var id = Guid.NewGuid();
        var heardAsTenant = 0;
        using var _ = broker.Subscribe(LiveSignalScope.ForTenant(new TenantId(id)), _ => { heardAsTenant++; return Task.CompletedTask; });

        await broker.PublishAsync(LiveSignalScope.ForActor(new PlatformActorId(id)), Inbox(), CancellationToken.None);

        Assert.Equal(0, heardAsTenant);
    }

    [Fact]
    public async Task EveryScreenOfOnePerson_HearsTheSignal()
    {
        var broker = NewBroker();
        var calls = 0;
        using var a = broker.Subscribe(Olena, _ => { calls++; return Task.CompletedTask; });
        using var b = broker.Subscribe(Olena, _ => { calls++; return Task.CompletedTask; });

        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ADisposedSubscription_IsNotCalled_AndIsForgotten()
    {
        var broker = NewBroker();
        var calls = 0;
        var subscription = broker.Subscribe(Olena, _ => { calls++; return Task.CompletedTask; });
        Assert.Equal(1, broker.SubscriptionCount);

        subscription.Dispose();
        subscription.Dispose(); // harmless twice

        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);

        Assert.Equal(0, calls);
        Assert.Equal(0, broker.SubscriptionCount);
    }

    // The publisher is an outbox handler: an exception reaching it would mark the message failed for EVERY other
    // subscriber of the same event. So one broken screen is logged, the rest still hear, and nothing is thrown.
    [Fact]
    public async Task ABrokenSubscriber_DoesNotStopTheOthers_AndDoesNotReachThePublisher()
    {
        var broker = NewBroker();
        var heard = 0;
        using var broken = broker.Subscribe(Olena, _ => throw new InvalidOperationException("a screen that crashed"));
        using var faulted = broker.Subscribe(Olena, _ => Task.FromException(new InvalidOperationException("an async crash")));
        using var fine = broker.Subscribe(Olena, _ => { heard++; return Task.CompletedTask; });

        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);

        Assert.Equal(1, heard);
    }

    // A screen that unsubscribes (or subscribes) from inside its own handler — a component re-rendering — must not
    // deadlock the broker or change the list it is walking.
    [Fact]
    public async Task ASubscriberMayDisposeItself_FromInsideItsOwnHandler()
    {
        var broker = NewBroker();
        IDisposable? self = null;
        var calls = 0;
        self = broker.Subscribe(Olena, _ => { calls++; self!.Dispose(); return Task.CompletedTask; });

        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);
        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);

        Assert.Equal(1, calls);
    }

    // OutboxDrainer runs handlers one after another with no timeout: a screen that hangs must not hold the whole outbox.
    // The publisher waits a bounded time and goes on; the others have already heard, and the hung one is not cancelled.
    [Fact]
    public async Task ASubscriberThatNeverFinishes_DoesNotHoldThePublisherBeyondTheWait()
    {
        var broker = new LiveSignalBroker(NullLogger<LiveSignalBroker>.Instance, TimeSpan.FromMilliseconds(150));
        var neverEnds = new TaskCompletionSource();
        var heard = 0;
        using var hung = broker.Subscribe(Olena, _ => neverEnds.Task);
        using var fine = broker.Subscribe(Olena, _ => { heard++; return Task.CompletedTask; });

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);
        watch.Stop();

        Assert.Equal(1, heard);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"the publisher waited {watch.Elapsed} for a hung subscriber");
        neverEnds.SetResult(); // let the background work finish
    }

    [Fact]
    public async Task APublisherThatIsCancelled_IsNotToldItsSubscribersAreSlow()
    {
        var broker = new LiveSignalBroker(NullLogger<LiveSignalBroker>.Instance, TimeSpan.FromSeconds(30));
        var neverEnds = new TaskCompletionSource();
        using var hung = broker.Subscribe(Olena, _ => neverEnds.Task);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await broker.PublishAsync(Olena, Inbox(), cts.Token));
        neverEnds.SetResult();
    }

    [Fact]
    public async Task PublishingToNobody_IsQuiet()
    {
        var broker = NewBroker();

        await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);

        Assert.Equal(0, broker.SubscriptionCount);
    }

    [Fact]
    public async Task SubscribingAndDisposingConcurrently_LeavesNothingBehind()
    {
        var broker = NewBroker();

        await Task.WhenAll(Enumerable.Range(0, 200).Select(_ => Task.Run(async () =>
        {
            using var subscription = broker.Subscribe(Olena, _ => Task.CompletedTask);
            await broker.PublishAsync(Olena, Inbox(), CancellationToken.None);
        })));

        Assert.Equal(0, broker.SubscriptionCount);
    }

    // ADR-0026 item 2: a signal carries no data. Two members — what changed, and the id of it — and nothing a
    // person could be identified by. A third member is the first step towards a second read path that skips every
    // access check, so adding one fails here and asks why.
    [Fact]
    public void ASignal_HasExactlyAKindAndAnId()
    {
        var members = typeof(LiveSignal).GetProperties().ToDictionary(p => p.Name, p => p.PropertyType);

        Assert.Equal(2, members.Count);
        Assert.Equal(typeof(LiveSignalKind), members[nameof(LiveSignal.Kind)]);
        Assert.Equal(typeof(Guid), members[nameof(LiveSignal.RefId)]);
    }
}
