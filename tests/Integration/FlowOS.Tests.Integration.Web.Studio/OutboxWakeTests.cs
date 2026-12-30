// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.LiveSignals;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7839 (D24-A0-9) — the outbox wakes the drain through PostgreSQL's NOTIFY. Three things have to be true, and each has
/// its own control, because «no notification arrived» passes for every reason it could fail to arrive:
/// the insert trigger notifies, a ROLLED-BACK insert notifies nobody (pg_notify is delivered at commit), and a killed
/// LISTEN connection is restored while the drain keeps working on its interval in the meantime.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class OutboxWakeTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    private static readonly TenantId Studio = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));

    [Fact]
    public async Task AnInsertIntoTheOutbox_IsFollowedByANotify()
    {
        using var factory = new PublicRoutesWebFactory(world.ConnectionString) { RunsBackgroundWork = true };
        await using var listener = await ListenAsync();

        await InsertAsync(factory, new PlatformActorId(Guid.NewGuid()));

        Assert.True(await listener.NextAsync(TimeSpan.FromSeconds(3)), "the insert committed but no NOTIFY reached a listener on flowos_outbox");
    }

    // The positive half is in the same run: the committed insert at the end proves the listener WORKS, so the silence
    // before it is the rollback's doing and not a deaf listener.
    [Fact]
    public async Task ARolledBackInsert_NotifiesNobody()
    {
        using var factory = new PublicRoutesWebFactory(world.ConnectionString) { RunsBackgroundWork = true };
        await using var listener = await ListenAsync();

        // The host starts on first use and writes into the outbox while it does; those are real notifications and would
        // read as the rolled-back insert's. Let the host come up, then wait until the channel has been quiet for a moment.
        _ = factory.Services;
        await listener.SettleAsync(TimeSpan.FromSeconds(1.5));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            await using var transaction = await context.Database.BeginTransactionAsync();
            context.Set<OutboxMessage>().Add(Row(new PlatformActorId(Guid.NewGuid())));
            await context.SaveChangesAsync();
            await transaction.RollbackAsync();
        }

        Assert.False(await listener.NextAsync(TimeSpan.FromSeconds(1.5)), "a rolled-back insert must not wake the drain");

        await InsertAsync(factory, new PlatformActorId(Guid.NewGuid()));
        Assert.True(await listener.NextAsync(TimeSpan.FromSeconds(3)), "the control: a committed insert must notify");
    }

    // A dead LISTEN connection costs latency, never delivery: the drain keeps its interval while it is down, and the
    // listener comes back by itself.
    [Fact]
    public async Task AKilledListenerConnection_IsRestored_AndTheDrainStillDeliversMeanwhile()
    {
        using var factory = new PublicRoutesWebFactory(world.ConnectionString) { RunsBackgroundWork = true };
        var signals = factory.Services.GetRequiredService<ILiveSignals>();
        var actor = new PlatformActorId(Guid.NewGuid());
        var arrived = new SemaphoreSlim(0);
        using var subscription = signals.Subscribe(LiveSignalScope.ForActor(actor), signal =>
        {
            if (signal.Kind == LiveSignalKind.InboxChanged)
                arrived.Release();
            return Task.CompletedTask;
        });

        // The control: the listener is up to begin with. «It came back» means nothing if it was never there. The hosted
        // listener opens its LISTEN connection asynchronously after the host starts, so one read of pg_stat_activity can run
        // before it exists (#7971) — wait for it, as the restored half below does.
        List<int> before = [];
        var listening = await WaitForAsync(async () => (before = await ListenerBackendsAsync()).Count > 0, TimeSpan.FromSeconds(10));
        Assert.True(listening, "the control: the LISTEN connection was not up within 10 s of the host starting");

        await TerminateAsync(before);

        // While it is down — the retry delay is longer than the check below — a row is still drained, by the interval.
        await InsertAsync(factory, actor);
        var interval = OutboxDrainWorker.DrainInterval;
        Assert.True(await arrived.WaitAsync(interval * 2), $"no signal within two drain intervals ({interval * 2}) of a dead listener — the interval fallback is broken");

        // And it is restored: a new backend with the listener's application name, not one of the killed ones.
        var restored = await WaitForAsync(async () => (await ListenerBackendsAsync()).Except(before).Any(), OutboxNotifyListener.RetryDelay + TimeSpan.FromSeconds(10));
        Assert.True(restored, "the LISTEN connection was not restored after it was killed");

        // After the reconnect the wake works again: the signal is quick, not an interval away.
        var clock = Stopwatch.StartNew();
        await InsertAsync(factory, actor);
        Assert.True(await arrived.WaitAsync(TimeSpan.FromSeconds(3)), "after the reconnect a committed insert did not wake the drain");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3));
    }

    private async Task<NotifyProbe> ListenAsync()
    {
        var connection = new NpgsqlConnection(world.ConnectionString);
        await connection.OpenAsync();
        var probe = new NotifyProbe(connection);
        await using var listen = new NpgsqlCommand($"LISTEN {OutboxNotifyListener.Channel}", connection);
        await listen.ExecuteNonQueryAsync();
        probe.Start();
        return probe;
    }

    private async Task<List<int>> ListenerBackendsAsync()
    {
        await using var connection = new NpgsqlConnection(world.ConnectionString);
        await connection.OpenAsync();
        // Only THIS world's database: every host in the test run listens under the same application name on the same server,
        // and killing a neighbour's listener (the latency test runs beside this one) turns its measurement into the fallback's.
        await using var command = new NpgsqlCommand(
            "SELECT pid FROM pg_stat_activity WHERE application_name = @name AND datname = @database", connection);
        command.Parameters.AddWithValue("name", OutboxNotifyListener.ApplicationName);
        command.Parameters.AddWithValue("database", new NpgsqlConnectionStringBuilder(world.ConnectionString).Database!);
        var pids = new List<int>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            pids.Add(reader.GetInt32(0));
        return pids;
    }

    private async Task TerminateAsync(IEnumerable<int> pids)
    {
        await using var connection = new NpgsqlConnection(world.ConnectionString);
        await connection.OpenAsync();
        foreach (var pid in pids)
        {
            await using var command = new NpgsqlCommand("SELECT pg_terminate_backend(@pid)", connection);
            command.Parameters.AddWithValue("pid", pid);
            await command.ExecuteScalarAsync();
        }
    }

    private static async Task<bool> WaitForAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < timeout)
        {
            if (await condition())
                return true;
            await Task.Delay(200);
        }

        return false;
    }

    private static OutboxMessage Row(PlatformActorId actor) => OutboxMessage.For(
        Studio,
        typeof(NotificationRequested).FullName!,
        JsonSerializer.Serialize(new { TenantId = Studio.Value, RecipientRef = $"actor:{actor.Value}", TemplateKey = "outbox.wake.test" }),
        DateTimeOffset.UtcNow);

    private static async Task InsertAsync(PublicRoutesWebFactory factory, PlatformActorId actor)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        context.Set<OutboxMessage>().Add(Row(actor));
        await context.SaveChangesAsync();
    }

    private sealed class NotifyProbe(NpgsqlConnection connection) : IAsyncDisposable
    {
        private readonly SemaphoreSlim _received = new(0);
        private CancellationTokenSource? _stop;
        private Task? _loop;

        public void Start()
        {
            connection.Notification += (_, _) => _received.Release();
            _stop = new CancellationTokenSource();
            _loop = Task.Run(async () =>
            {
                try
                {
                    while (!_stop.IsCancellationRequested)
                        await connection.WaitAsync(_stop.Token);
                }
                catch (OperationCanceledException)
                {
                }
            });
        }

        public Task<bool> NextAsync(TimeSpan timeout) => _received.WaitAsync(timeout);

        // Consumes notifications until the channel has been quiet for `quiet` (bounded, so a host that never goes quiet
        // fails the test instead of hanging it).
        public async Task SettleAsync(TimeSpan quiet)
        {
            for (var i = 0; i < 20; i++)
            {
                if (!await _received.WaitAsync(quiet))
                    return;
            }

            throw new InvalidOperationException("the outbox channel never went quiet — the host keeps writing into the outbox");
        }

        public async ValueTask DisposeAsync()
        {
            if (_stop is not null)
                await _stop.CancelAsync();
            if (_loop is not null)
                await _loop;
            _stop?.Dispose();
            _received.Dispose();
            await connection.DisposeAsync();
        }
    }
}
