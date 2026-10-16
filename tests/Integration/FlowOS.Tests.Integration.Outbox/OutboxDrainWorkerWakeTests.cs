// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7839 (D24-A0-9) — what a WAKE must and must not do to the drain worker, run against a real PostgreSQL and the real
// worker. The point of the wake is latency; the two things it must not cost are the OLD RETRY CADENCE (the drain has no
// backoff of its own: a failed message is retried on every drain and poisoned after MaxAttempts) and a drain that runs
// back to back under a steady stream of inserts. Both were found in review (QA, Tesseract) — the first would have turned a
// one-second blip into a message that is never delivered.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class OutboxDrainWorkerWakeTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public OutboxDrainWorkerWakeTests(OutboxFixture db) => _db = db;

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    // A failure that a second would have cured — a deadlock, a dropped connection — and then a healthy handler.
    [Fact]
    public async Task AMessageThatFailsOnce_IsNotPoisonedByAStreamOfNotifies_AndIsDeliveredOnTheNextInterval()
    {
        var eventType = $"FlowOS.Test.Wake.Blip.{Guid.NewGuid():N}";
        var handler = new BlipHandler(eventType, failFor: TimeSpan.FromSeconds(1.5));
        await using var host = Host(handler);
        var id = await SeedAsync(eventType);

        await host.Worker.StartAsync(CancellationToken.None);
        try
        {
            // Five seconds of the old cadence is ~25 s of tolerance; a notify every 5 ms for 2.5 s is what would burn it.
            using var stream = Notifies(host.Wake, TimeSpan.FromMilliseconds(5));
            await Task.Delay(TimeSpan.FromSeconds(2.5));

            var during = await ReadAsync(id);
            Assert.Equal(1, during.Attempts);
            Assert.Null(during.HandledAtUtc);
            Assert.True(during.Attempts < OutboxDrainer.MaxAttempts, "a notify stream burnt the retries of a failing message");

            await stream.StopAsync();
            Assert.True(
                await WaitForAsync(async () => (await ReadAsync(id)).HandledAtUtc is not null, OutboxDrainWorker.DrainInterval * 2),
                "the message was never delivered after the handler recovered");
        }
        finally
        {
            await host.Worker.StopAsync(CancellationToken.None);
        }
    }

    // The latency side, and the control of the test above: with NOTHING failing the same stream drains at once.
    [Fact]
    public async Task AHealthyMessage_IsDrainedOnAWake_WithoutWaitingTheInterval()
    {
        var eventType = $"FlowOS.Test.Wake.Healthy.{Guid.NewGuid():N}";
        await using var host = Host(new BlipHandler(eventType, failFor: TimeSpan.Zero));

        await host.Worker.StartAsync(CancellationToken.None);
        try
        {
            // The first tick has run and the worker is idle in its gap.
            await Task.Delay(TimeSpan.FromMilliseconds(400));
            var id = await SeedAsync(eventType);
            host.Wake.Notify();

            Assert.True(
                await WaitForAsync(async () => (await ReadAsync(id)).HandledAtUtc is not null, TimeSpan.FromSeconds(1.5)),
                $"a healthy message was not drained within 1.5 s of a wake (the interval is {OutboxDrainWorker.DrainInterval.TotalSeconds:F0} s)");
        }
        finally
        {
            await host.Worker.StopAsync(CancellationToken.None);
        }
    }

    // MinimumGap: a wake every millisecond must not make the drain run back to back.
    [Fact]
    public async Task AStreamOfNotifies_DoesNotMakeTheDrainRunBackToBack()
    {
        await using var host = Host();

        await host.Worker.StartAsync(CancellationToken.None);
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(400));
            var before = host.Registry.Get("outbox-drain")!.TotalTicks;

            using var stream = Notifies(host.Wake, TimeSpan.FromMilliseconds(1));
            await Task.Delay(TimeSpan.FromSeconds(1));
            await stream.StopAsync();

            var ticks = host.Registry.Get("outbox-drain")!.TotalTicks - before;
            var ceiling = (long)(TimeSpan.FromSeconds(1) / OutboxDrainWorker.MinimumGap) + 3;

            Assert.True(ticks <= ceiling, $"{ticks} drains in one second under a notify stream; the floor allows about {ceiling}");
            Assert.True(ticks >= 5, $"only {ticks} drains in one second under a notify stream — the wake is not waking the worker");
        }
        finally
        {
            await host.Worker.StopAsync(CancellationToken.None);
        }
    }

    private WorkerHost Host(params IOutboxEventHandler[] handlers)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<OutboxDbContext>(o => o.UseNpgsql(_db.ConnectionString));
        services.AddScoped<OutboxDrainer>();
        services.AddSingleton<OutboxWake>();
        foreach (var handler in handlers)
            services.AddSingleton(handler);
        services.AddHeartbeatWorker<OutboxDrainWorker>("outbox-drain", OutboxDrainWorker.DrainInterval);

        var provider = services.BuildServiceProvider();
        var worker = provider.GetServices<IHostedService>().OfType<OutboxDrainWorker>().Single();
        return new WorkerHost(provider, worker);
    }

    private async Task<Guid> SeedAsync(string eventType)
    {
        await using var log = Log();
        var message = OutboxMessage.For(new TenantId(Guid.NewGuid()), eventType, "{}", DateTimeOffset.UtcNow);
        log.Messages.Add(message);
        await log.SaveChangesAsync();
        return message.Id;
    }

    private async Task<OutboxMessage> ReadAsync(Guid id)
    {
        await using var log = Log();
        return await log.Messages.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private static async Task<bool> WaitForAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < timeout)
        {
            if (await condition())
                return true;
            await Task.Delay(50);
        }

        return false;
    }

    private static NotifyStream Notifies(OutboxWake wake, TimeSpan every) => new(wake, every);

    private sealed class NotifyStream : IDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        public NotifyStream(OutboxWake wake, TimeSpan every)
        {
            _loop = Task.Run(async () =>
            {
                try
                {
                    while (!_stop.IsCancellationRequested)
                    {
                        wake.Notify();
                        await Task.Delay(every, _stop.Token);
                    }
                }
                catch (OperationCanceledException)
                {
                }
            });
        }

        public async Task StopAsync()
        {
            await _stop.CancelAsync();
            await _loop;
        }

        public void Dispose()
        {
            _stop.Cancel();
            _loop.GetAwaiter().GetResult();
            _stop.Dispose();
        }
    }

    private sealed class WorkerHost(ServiceProvider provider, OutboxDrainWorker worker) : IAsyncDisposable
    {
        public OutboxDrainWorker Worker { get; } = worker;

        public OutboxWake Wake => provider.GetRequiredService<OutboxWake>();

        public IWorkerHeartbeatRegistry Registry => provider.GetRequiredService<IWorkerHeartbeatRegistry>();

        public ValueTask DisposeAsync() => provider.DisposeAsync();
    }

    // Fails for the first `failFor` after its first call, then succeeds.
    private sealed class BlipHandler(string eventType, TimeSpan failFor) : IOutboxEventHandler
    {
        private Stopwatch? _sinceFirstCall;

        public string EventType { get; } = eventType;

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            _sinceFirstCall ??= Stopwatch.StartNew();
            if (_sinceFirstCall.Elapsed < failFor)
                throw new InvalidOperationException("test.transient_failure");

            return Task.CompletedTask;
        }
    }
}
