// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.AirAlarm;

public sealed class AirAlarmPollerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static AlarmReadResult Red(string provider) =>
        AlarmReadResult.Of(new AlarmSnapshot(provider, T0, new Dictionary<string, AlarmLevel> { ["22"] = AlarmLevel.Red }));

    private static (AirAlarmPoller Poller, MemoryStore Store) Build(bool flagOn, string active, params FakeSource[] sources)
    {
        var store = new MemoryStore();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<IAlarmSignalStore>(_ => store);
        services.AddScoped<AlarmSignalReconciler>();
        var poller = new AirAlarmPoller(
            sources,
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new Gate(flagOn),
            Options.Create(new AirAlarmOptions { ActiveSource = active }),
            NullLogger<AirAlarmPoller>.Instance);
        return (poller, store);
    }

    [Fact]
    public async Task WithTheFlagOff_NoAdapterIsAsked()
    {
        var source = new FakeSource("alerts.in.ua", Red("alerts.in.ua"));
        var (poller, store) = Build(false, "alerts.in.ua", source);

        await poller.PollAsync(default);

        Assert.Equal(0, source.Reads);
        Assert.Empty(store.Held);
    }

    [Fact]
    public async Task OnlyTheActiveAdapterIsRead_TheOtherIsNeverAskedAndNeverCompared()
    {
        var primary = new FakeSource("alerts.in.ua", Red("alerts.in.ua"));
        var fallback = new FakeSource("siren.pp.ua", AlarmReadResult.Of(new AlarmSnapshot("siren.pp.ua", T0, new Dictionary<string, AlarmLevel> { ["22"] = AlarmLevel.None })));
        var (poller, store) = Build(true, "alerts.in.ua", primary, fallback);

        var changed = await poller.PollAsync(default);

        Assert.Equal(1, changed);
        Assert.Equal((1, 0), (primary.Reads, fallback.Reads));
        Assert.Equal(AlarmLevel.Red, store.Held["22"].Level);
    }

    [Fact]
    public async Task SwitchingTheActiveSource_ReadsTheOtherOne_AndOnlyThat()
    {
        var primary = new FakeSource("alerts.in.ua", Red("alerts.in.ua"));
        var fallback = new FakeSource("siren.pp.ua", Red("siren.pp.ua"));
        var (poller, _) = Build(true, "siren.pp.ua", primary, fallback);

        await poller.PollAsync(default);

        Assert.Equal((0, 1), (primary.Reads, fallback.Reads));
    }

    [Fact]
    public async Task ASourceNoAdapterAnswersTo_ReadsNothing()
    {
        var primary = new FakeSource("alerts.in.ua", Red("alerts.in.ua"));
        var (poller, store) = Build(true, "siren.pp.ua", primary);

        var changed = await poller.PollAsync(default);

        Assert.Equal(0, changed);
        Assert.Equal(0, primary.Reads);
        Assert.Empty(store.Held);
    }

    [Fact]
    public async Task AFailedRead_ChangesNothing_AndNeverClearsAHeldAlarm()
    {
        var source = new FakeSource("alerts.in.ua", Red("alerts.in.ua"));
        var (poller, store) = Build(true, "alerts.in.ua", source);
        await poller.PollAsync(default);

        source.Next = AlarmReadResult.Failed;
        var changed = await poller.PollAsync(default);

        Assert.Equal(0, changed);
        Assert.Equal(AlarmLevel.Red, store.Held["22"].Level);
    }

    [Fact]
    public async Task AnUnchangedRead_ChangesNothing()
    {
        var source = new FakeSource("alerts.in.ua", Red("alerts.in.ua"));
        var (poller, store) = Build(true, "alerts.in.ua", source);
        await poller.PollAsync(default);
        var savesBefore = store.Saves;

        source.Next = AlarmReadResult.Unchanged;
        await poller.PollAsync(default);

        Assert.Equal(savesBefore, store.Saves);
    }

    [Fact]
    public void TheAirAlarmTypes_CreateNoNotification()
    {
        var types = typeof(AirAlarmPoller).Assembly.GetTypes().Where(t => t.Namespace == typeof(AirAlarmPoller).Namespace).ToList();

        Assert.NotEmpty(types);
        Assert.DoesNotContain(types, t => typeof(FlowOS.BuildingBlocks.Infrastructure.Outbox.IOutboxEventHandler).IsAssignableFrom(t));
        Assert.DoesNotContain(types, t => t.Name.Contains("Notification", StringComparison.Ordinal));
    }

    private sealed class FakeSource(string provider, AlarmReadResult next) : IAlarmSignalSource
    {
        public string Provider => provider;

        public AlarmReadResult Next { get; set; } = next;

        public int Reads { get; private set; }

        public Task<AlarmReadResult> ReadAsync(CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Next);
        }
    }

    private sealed class Gate(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on && flag == ReleaseFlags.IntegrationsAirAlarmSource;
    }

    private sealed class MemoryStore : IAlarmSignalStore
    {
        public Dictionary<string, RegionAlarmState> Held { get; } = [];

        public int Saves { get; private set; }

        public Task<IReadOnlyDictionary<string, RegionAlarmState>> LoadAsync(string provider, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, RegionAlarmState>>(Held.Values.Where(s => s.Provider == provider).ToDictionary(s => s.RegionId));

        public Task<bool> SaveAsync(IReadOnlyCollection<RegionAlarmState> changed, IReadOnlyCollection<AlarmSignalInboxEntry> inbox, CancellationToken cancellationToken)
        {
            Saves++;
            foreach (var state in changed)
                Held[state.RegionId] = state;
            return Task.FromResult(true);
        }
    }
}
