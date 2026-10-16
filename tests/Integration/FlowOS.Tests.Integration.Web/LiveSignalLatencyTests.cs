// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7452 (A3, ADR-0026, D24-K8, D24-A0-5) — how long «live» takes today: from the COMMIT of an outbox row to the signal
/// reaching a subscriber, through the real host, the real <c>OutboxDrainWorker</c> and the real handler.
/// </summary>
/// <remarks>
/// <para>
/// D24-K8 asks for the measured number BEFORE the word «live» is promised, and D24-A0-5 sets the rule that follows:
/// p95 above 2 s → wake the drain from <c>NOTIFY</c> on insert (as its own task, not a shorter interval). The interval
/// is 5 s (<see cref="OutboxDrainWorker.DrainInterval"/>), so by construction the delay is about uniform between 0 and
/// 5 s plus the handler; this test measures it instead of reasoning about it, and prints p50 / p95 / max.
/// </para>
/// <para>
/// The sample is taken at RANDOM phases of the drain cycle — a fixed gap would measure one point of the cycle and report
/// it as the distribution. The default of 6 samples keeps CI honest about the pipeline working end to end (it asserts a
/// loose ceiling, not the number); <c>FLOWOS_LIVE_SIGNAL_SAMPLES=30</c> gives the figures worth quoting.
/// </para>
/// <para>
/// The row is written directly, with the event type the handler reads: what is measured is the drain, which does not
/// care which event it carries. Nothing else subscribes to <c>NotificationRequested</c>, so the synthetic row triggers no
/// notification.
/// </para>
/// </remarks>
[Trait("Category", "RequiresContainer")]
public sealed class LiveSignalLatencyTests(ScenarioWorld world, ITestOutputHelper output) : IClassFixture<ScenarioWorld>
{
    private static readonly TenantId Studio = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    [Fact]
    public async Task ASignal_ReachesTheSubscriber_AfterTheOutboxDrains_AndTheDelayIsMeasured()
    {
        var samples = int.TryParse(Environment.GetEnvironmentVariable("FLOWOS_LIVE_SIGNAL_SAMPLES"), out var n) && n > 0 ? n : 6;
        var drain = OutboxDrainWorker.DrainInterval;

        using var factory = new PublicRoutesWebFactory(world.ConnectionString);
        var signals = factory.Services.GetRequiredService<ILiveSignals>();
        var actor = new PlatformActorId(Guid.NewGuid());
        var arrived = new Queue<TaskCompletionSource<TimeSpan>>();
        var clock = new Stopwatch();
        var pending = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var subscription = signals.Subscribe(LiveSignalScope.ForActor(actor), signal =>
        {
            if (signal.Kind == LiveSignalKind.InboxChanged)
                pending.TrySetResult(clock.ElapsedTicks);
            return Task.CompletedTask;
        });

        var delays = new List<TimeSpan>();
        for (var i = 0; i < samples; i++)
        {
            // A random phase of the drain cycle, so the sample covers the cycle and not one point of it.
            await Task.Delay(RandomNumberGenerator.GetInt32((int)drain.TotalMilliseconds));

            pending = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            // Started BEFORE the insert, not after: the drain can pick the row up within milliseconds of the commit, and a
            // signal that arrived before a restart placed after it would be measured from the previous sample.
            clock.Restart();
            await InsertAsync(factory, actor);

            var done = await Task.WhenAny(pending.Task, Task.Delay(drain * 4));
            Assert.True(done == pending.Task, $"sample {i + 1}: no signal within {drain * 4} — the row was written but never turned into a signal");
            delays.Add(TimeSpan.FromTicks(await pending.Task * TimeSpan.TicksPerSecond / Stopwatch.Frequency));
        }

        var ordered = delays.OrderBy(d => d).ToList();
        var p50 = Percentile(ordered, 0.50);
        var p95 = Percentile(ordered, 0.95);
        output.WriteLine($"{samples} samples, drain interval {drain.TotalSeconds:F0} s, random phase: "
            + $"p50 {p50.TotalSeconds:F2} s · p95 {p95.TotalSeconds:F2} s · max {ordered[^1].TotalSeconds:F2} s · min {ordered[0].TotalSeconds:F2} s");
        output.WriteLine("D24-A0-5 / D24-A0-9: p95 above 2 s → wake the drain from NOTIFY on insert (#7839). This run: p95 "
            + (p95 > TimeSpan.FromSeconds(2) ? "IS" : "is NOT") + " above 2 s.");

        // A ceiling that catches a pipeline that stopped working: even without the wake, nothing may take two drain cycles.
        Assert.True(ordered[^1] < drain * 2, $"the slowest signal took {ordered[^1]} — more than two drain cycles ({drain * 2})");

        // #7839 (D24-A0-9) — done when p95 is at or below 2 s on this same measurement: the drain is woken by a NOTIFY on
        // insert, so the delay is the handler and a round trip, not the rest of a five-second cycle.
        Assert.True(p95 <= TimeSpan.FromSeconds(2), $"p95 {p95.TotalSeconds:F2} s is above the 2 s the owner asked for (D24-A0-9)");
    }

    private static async Task InsertAsync(PublicRoutesWebFactory factory, PlatformActorId actor)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        context.Set<OutboxMessage>().Add(OutboxMessage.For(
            Studio,
            typeof(NotificationRequested).FullName!,
            JsonSerializer.Serialize(new { TenantId = Studio.Value, RecipientRef = $"actor:{actor.Value}", TemplateKey = "live.signal.latency" }),
            DateTimeOffset.UtcNow));
        await context.SaveChangesAsync();
    }

    // Nearest-rank, which is what a small sample can honestly say.
    private static TimeSpan Percentile(IReadOnlyList<TimeSpan> sortedAscending, double p)
        => sortedAscending[Math.Clamp((int)Math.Ceiling(p * sortedAscending.Count) - 1, 0, sortedAscending.Count - 1)];
}
