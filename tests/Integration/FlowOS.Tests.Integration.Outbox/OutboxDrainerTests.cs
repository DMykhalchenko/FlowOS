using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// ADR-0015 / #2550 — the drain. Written against OutboxDrainer rather than the BackgroundService that
// ticks it: a worker you can only observe by waiting for a timer is a worker whose behaviour nobody
// actually asserts.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class OutboxDrainerTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    public OutboxDrainerTests(OutboxFixture db) => _db = db;

    private const string ClientCreated = "FlowOS.Modules.CRM.Domain.Events.ClientCreated";
    private const string ClientInactivated = "FlowOS.Modules.CRM.Domain.Events.ClientInactivated";

    private CrmDbContext Crm() => new(new DbContextOptionsBuilder<CrmDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private OutboxDrainer Drainer(OutboxDbContext log, params IOutboxEventHandler[] handlers) =>
        new(log, handlers, TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

    // Each test owns its own tenant, so the shared container's log can be read without one test seeing
    // another's events.
    private async Task<TenantId> SeedClientAsync()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await using var db = Crm();
        db.Clients.Add(Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true));
        await db.SaveChangesAsync();
        return tenant;
    }

    private async Task<List<OutboxMessage>> EventsForAsync(TenantId tenant)
    {
        await using var log = Log();
        return await log.Messages.Where(m => m.TenantId == tenant).OrderBy(m => m.Sequence).ToListAsync();
    }

    private sealed class RecordingHandler : IOutboxEventHandler
    {
        private readonly TenantId _only;
        private readonly Func<OutboxMessage, Task>? _onHandle;

        public RecordingHandler(string eventType, TenantId only, Func<OutboxMessage, Task>? onHandle = null)
        {
            EventType = eventType;
            _only = only;
            _onHandle = onHandle;
        }

        public string EventType { get; }
        public List<long> Seen { get; } = [];

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            if (message.TenantId != _only)
            {
                return Task.CompletedTask;  // another test's event on the shared log
            }

            Seen.Add(message.Sequence);
            return _onHandle?.Invoke(message) ?? Task.CompletedTask;
        }
    }

    // #7756 — two drains that overlap must take DIFFERENT rows. Without the claim both read the same first batch
    // and every message in it is handled twice; the handler is slow on purpose so the two reads overlap for
    // certain rather than by luck.
    [Fact]
    public async Task TwoOverlappingDrains_DeliverEveryMessageExactlyOnce()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await using (var db = Crm())
        {
            for (var i = 0; i < 6; i++)
                db.Clients.Add(Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true));
            await db.SaveChangesAsync();
        }

        var seen = new System.Collections.Concurrent.ConcurrentBag<long>();
        var slow = new RecordingHandler(ClientCreated, tenant, async m =>
        {
            seen.Add(m.Sequence);
            await Task.Delay(300);
        });

        await using var logA = Log();
        await using var logB = Log();
        await Task.WhenAll(
            Drainer(logA, slow).DrainAsync(3, CancellationToken.None),
            Drainer(logB, slow).DrainAsync(3, CancellationToken.None));

        // What each overlapping drain claimed is disjoint; the rest is picked up by the next drain, as in production.
        await using var logC = Log();
        await Drainer(logC, slow).DrainAsync(500, CancellationToken.None);

        Assert.Equal(6, seen.Count);
        Assert.Equal(6, seen.Distinct().Count());
        await using var after = Log();
        Assert.All(await after.Messages.Where(m => m.TenantId == tenant).ToListAsync(), m => Assert.NotNull(m.HandledAtUtc));
    }

    // The positive control for the test above: a drain that finds its rows locked skips them rather than waiting for
    // them, and skipping is not stamping — they are still unhandled for whoever holds them.
    [Fact]
    public async Task ADrainThatFindsEveryRowClaimed_HandlesNothing_AndStampsNothing()
    {
        var tenant = await SeedClientAsync();
        var release = new TaskCompletionSource();
        var entered = new TaskCompletionSource();
        var holder = new RecordingHandler(ClientCreated, tenant, async _ =>
        {
            entered.TrySetResult();
            await release.Task;
        });

        await using var logA = Log();
        var holding = Drainer(logA, holder).DrainAsync(500, CancellationToken.None);
        await entered.Task;

        await using var logB = Log();
        var other = new RecordingHandler(ClientCreated, tenant);
        var handledByB = await Drainer(logB, other).DrainAsync(500, CancellationToken.None);

        Assert.Equal(0, handledByB);
        Assert.Empty(other.Seen);

        release.SetResult();
        await holding;
        Assert.Single(holder.Seen);
    }

    [Fact]
    public async Task ASubscribedEvent_ReachesItsHandler_AndIsStampedHandled()
    {
        var tenant = await SeedClientAsync();

        await using var log = Log();
        var handler = new RecordingHandler(ClientCreated, tenant);

        await Drainer(log, handler).DrainAsync(500, CancellationToken.None);

        Assert.Single(handler.Seen);
        Assert.All(await EventsForAsync(tenant), m => Assert.NotNull(m.HandledAtUtc));
    }

    // The drain's contract is "what happened, in the order it became true". Two events about one
    // aggregate reaching a handler backwards would let a projection apply an inactivation before the
    // creation it belongs to.
    [Fact]
    public async Task EventsAboutOneAggregate_ReachTheHandlerInCommitOrder()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        {
            var client = Client.Create(tenant, "Олег", $"П{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);
            db.Clients.Add(client);
            await db.SaveChangesAsync();

            client.Inactivate();
            await db.SaveChangesAsync();
        }

        await using var log = Log();
        var created = new RecordingHandler(ClientCreated, tenant);
        var inactivated = new RecordingHandler(ClientInactivated, tenant);

        await Drainer(log, created, inactivated).DrainAsync(500, CancellationToken.None);

        Assert.Single(created.Seen);
        Assert.Single(inactivated.Seen);
        Assert.True(created.Seen[0] < inactivated.Seen[0]);
    }

    // Delivery is at-least-once BY CONSTRUCTION — the worker can die after the handler did its work and
    // before the row is stamped. This is not a flaw to engineer away; it is the contract, so the test
    // states it: a replayed event is handed to the handler AGAIN, and the handler must be idempotent.
    [Fact]
    public async Task AnEventHandledButNotStamped_IsHandedToTheHandlerAgain()
    {
        var tenant = await SeedClientAsync();

        await using (var log = Log())
        {
            await Drainer(log, new RecordingHandler(ClientCreated, tenant)).DrainAsync(500, CancellationToken.None);
        }

        // Simulate the crash: the work was done, the stamp never landed.
        await using (var log = Log())
        {
            foreach (var m in await log.Messages.Where(m => m.TenantId == tenant).ToListAsync())
            {
                log.Entry(m).Property(nameof(OutboxMessage.HandledAtUtc)).CurrentValue = null;
            }

            await log.SaveChangesAsync();
        }

        await using var second = Log();
        var replayed = new RecordingHandler(ClientCreated, tenant);
        await Drainer(second, replayed).DrainAsync(500, CancellationToken.None);

        Assert.Single(replayed.Seen);
    }

    // #9211 — a redeploy cancels the drain part-way through a batch. What the handlers already did is committed elsewhere
    // (a notification row that is Sent seconds later), so rolling their stamps back replays the whole batch to the next
    // instance and the user is notified twice. The messages handled before the stop stay stamped; only the one in flight
    // is left for the next drain.
    [Fact]
    public async Task ADrainCancelledMidBatch_KeepsTheStampsOfWhatItAlreadyHandled()
    {
        var tenant = new TenantId(Guid.NewGuid());
        await using (var db = Crm())
        {
            for (var i = 0; i < 3; i++)
                db.Clients.Add(Client.Create(tenant, "Ніна", $"Д{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true));
            await db.SaveChangesAsync();
        }

        using var stopping = new CancellationTokenSource();
        var calls = 0;
        var handler = new RecordingHandler(ClientCreated, tenant, _ =>
        {
            if (++calls == 1)
            {
                stopping.Cancel();
                return Task.CompletedTask;
            }

            throw new OperationCanceledException(stopping.Token);
        });

        await using (var log = Log())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => Drainer(log, handler).DrainAsync(500, stopping.Token));
        }

        var after = await EventsForAsync(tenant);
        Assert.Equal(1, after.Count(m => m.HandledAtUtc is not null));
        Assert.Equal(2, after.Count(m => m.HandledAtUtc is null));
    }

    // A handler that keeps throwing must not stall the log, and must not be quietly forgotten either.
    // "Marked handled" would be the worst outcome: the system would believe a message was delivered
    // that never was — the exact lie ADR-0015 exists to end.
    [Fact]
    public async Task AFailingHandler_StopsRetryingAfterMaxAttempts_AndTheEventIsNeverClaimedDelivered()
    {
        var tenant = await SeedClientAsync();
        var boom = new RecordingHandler(ClientCreated, tenant, _ => throw new InvalidOperationException("boom"));

        for (var i = 0; i < OutboxDrainer.MaxAttempts + 2; i++)
        {
            await using var log = Log();
            await Drainer(log, boom).DrainAsync(500, CancellationToken.None);
        }

        var message = Assert.Single(await EventsForAsync(tenant));

        Assert.Null(message.HandledAtUtc);                          // never claimed as delivered
        Assert.Equal(OutboxDrainer.MaxAttempts, message.Attempts);  // and it stopped retrying
        Assert.Equal("boom", message.LastError);                    // with the reason on the row
        Assert.Equal(OutboxDrainer.MaxAttempts, boom.Seen.Count);
    }

    // #6006 — a poisoned message must be told to someone, once. Counting through a MeterListener because
    // the counter is the Grafana-visible half of the signal.
    [Fact]
    public async Task AMessageCrossingMaxAttempts_RaisesThePoisonedSignalOnce_AndOneBelowItDoesNot()
    {
        var tenant = await SeedClientAsync();
        var boom = new RecordingHandler(ClientCreated, tenant, _ => throw new InvalidOperationException("boom"));
        var poisoned = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == OutboxDrainer.MeterName && instrument.Name == OutboxDrainer.PoisonedCounterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            if (tags.ToArray().Any(t => t.Key == "event_type" && (string?)t.Value == ClientCreated))
            {
                Interlocked.Add(ref poisoned, (int)value);
            }
        });
        listener.Start();

        for (var i = 0; i < OutboxDrainer.MaxAttempts - 1; i++)
        {
            await using var log = Log();
            await Drainer(log, boom).DrainAsync(500, CancellationToken.None);
        }

        Assert.Equal(0, Volatile.Read(ref poisoned));  // below the ceiling: no alert

        for (var i = 0; i < 3; i++)  // the crossing tick, then ticks that must stay silent
        {
            await using var log = Log();
            await Drainer(log, boom).DrainAsync(500, CancellationToken.None);
        }

        Assert.Equal(1, Volatile.Read(ref poisoned));
    }

    // #5262 — the isolation property. Before this, OutboxDrainer ran every subscriber of one message
    // inside a single try, so a throwing FIRST handler denied the event to every co-subscriber registered
    // after it. Registration order here (throwing handler first) is deliberate: it is the shape that used
    // to fail.
    [Fact]
    public async Task AFailingHandler_DoesNotPreventACoSubscriber_FromRunning()
    {
        var tenant = await SeedClientAsync();
        var boom = new RecordingHandler(ClientCreated, tenant, _ => throw new InvalidOperationException("boom"));
        var ok = new RecordingHandler(ClientCreated, tenant);

        await using var log = Log();
        await Drainer(log, boom, ok).DrainAsync(500, CancellationToken.None);

        Assert.Single(boom.Seen);
        Assert.Single(ok.Seen);  // ran despite the earlier handler throwing
    }

    // #5262 — the documented cost of NOT tracking attempts per (message, handler): Attempts/LastError
    // stay on the message row, so a retry re-invokes every subscriber for that message, including one
    // that already succeeded. This is the contract docs/architecture/domain-event-outbox.md → "Per-handler
    // isolation, and what a retry still does" states explicitly, and it is exactly the idempotency
    // ADR-0015 already demands of every handler under at-least-once delivery — a co-subscriber's failure
    // just makes the "seen twice" case reachable by a different path than a worker crash.
    [Fact]
    public async Task ARetryAfterACoSubscriberFailure_ReInvokesAHandlerThatAlreadySucceeded()
    {
        var tenant = await SeedClientAsync();
        var succeeds = new RecordingHandler(ClientCreated, tenant);
        var alwaysFails = new RecordingHandler(ClientCreated, tenant, _ => throw new InvalidOperationException("boom"));

        await using (var log = Log())
        {
            await Drainer(log, succeeds, alwaysFails).DrainAsync(500, CancellationToken.None);
        }

        await using (var log = Log())
        {
            await Drainer(log, succeeds, alwaysFails).DrainAsync(500, CancellationToken.None);
        }

        Assert.Equal(2, succeeds.Seen.Count);  // re-invoked on the second attempt despite succeeding on the first
        Assert.Equal(2, alwaysFails.Seen.Count);
        Assert.Null((await EventsForAsync(tenant)).Single().HandledAtUtc);
    }

    // Most of the 108 event types have no subscriber today. Such a row must not wedge the drain: it is
    // read in commit order, so unsubscribed events left unhandled would refill every batch forever and
    // the drain would never reach a row anyone wants.
    [Fact]
    public async Task AnEventNobodySubscribesTo_DoesNotBlockTheOnesSomebodyDoes()
    {
        var tenant = new TenantId(Guid.NewGuid());

        await using (var db = Crm())
        {
            var client = Client.Create(tenant, "Марія", $"К{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.com", gdprConsentGiven: true);
            db.Clients.Add(client);          // ClientCreated — nobody subscribes to it here
            await db.SaveChangesAsync();

            client.Inactivate();             // ClientInactivated — this one is wanted
            await db.SaveChangesAsync();
        }

        await using var log = Log();
        var wanted = new RecordingHandler(ClientInactivated, tenant);

        await Drainer(log, wanted).DrainAsync(500, CancellationToken.None);

        Assert.Single(wanted.Seen);
        Assert.All(await EventsForAsync(tenant), m => Assert.NotNull(m.HandledAtUtc));
    }
}
