// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Application.AirAlarm;

public sealed class AlarmSignalReconcilerTests
{
    private const string Provider = "alerts.in.ua";
    private static readonly DateTimeOffset T0 = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private static AlarmSnapshot Snapshot(DateTimeOffset at, params (string Region, AlarmLevel Level)[] levels) =>
        new(Provider, at, levels.ToDictionary(l => l.Region, l => l.Level));

    private static (AlarmSignalReconciler Reconciler, FakeStore Store) Build(FakeStore? store = null)
    {
        store ??= new FakeStore();
        return (new AlarmSignalReconciler(store, new FixedClock(T0.AddSeconds(5))), store);
    }

    private static IEnumerable<RegionAlarmChanged> Events(FakeStore store) =>
        store.Held.Values.SelectMany(s => s.DomainEvents).OfType<RegionAlarmChanged>();

    [Fact]
    public async Task AUnitGoingRed_IsRecordedOnce_AsAnActiveSignal()
    {
        var (reconciler, store) = Build();

        var changed = await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Red)), default);

        Assert.Equal(1, changed);
        var signal = Assert.Single(Events(store));
        Assert.True(signal.IsActive);
        Assert.Equal(("22", AlarmLevel.None, AlarmLevel.Red), (signal.RegionId, signal.PreviousLevel, signal.Level));
        Assert.Equal(Provider, signal.Provider);
        Assert.Equal(T0, signal.ObservedAtUtc);
        Assert.Equal(T0.AddSeconds(5), signal.ReceivedAtUtc);
        Assert.Single(store.Inbox);
    }

    [Fact]
    public async Task AnUnchangedSnapshot_RecordsAndEmitsNothing()
    {
        var (reconciler, store) = Build();
        await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Red), ("31", AlarmLevel.None)), default);
        store.ClearEvents();
        var inboxBefore = store.Inbox.Count;

        var changed = await reconciler.ReconcileAsync(Snapshot(T0.AddSeconds(15), ("22", AlarmLevel.Red), ("31", AlarmLevel.None)), default);

        Assert.Equal(0, changed);
        Assert.Empty(Events(store));
        Assert.Equal(inboxBefore, store.Inbox.Count);
    }

    [Fact]
    public async Task AUnitThatWasNeverSeenOtherwiseThanQuiet_IsNotStored()
    {
        var (reconciler, store) = Build();

        var changed = await reconciler.ReconcileAsync(Snapshot(T0, ("31", AlarmLevel.None)), default);

        Assert.Equal(0, changed);
        Assert.Empty(store.Held);
    }

    [Fact]
    public async Task ARedUnitClearing_IsRecordedAsCleared()
    {
        var (reconciler, store) = Build();
        await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Red)), default);
        store.ClearEvents();

        await reconciler.ReconcileAsync(Snapshot(T0.AddMinutes(20), ("22", AlarmLevel.None)), default);

        var signal = Assert.Single(Events(store));
        Assert.False(signal.IsActive);
        Assert.Equal((AlarmLevel.Red, AlarmLevel.None), (signal.PreviousLevel, signal.Level));
    }

    [Fact]
    public async Task Yellow_IsCarried_ButIsNeverAnActiveSignal()
    {
        var (reconciler, store) = Build();

        await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Yellow)), default);

        var signal = Assert.Single(Events(store));
        Assert.Equal(AlarmLevel.Yellow, signal.Level);
        Assert.False(signal.IsActive);
    }

    [Fact]
    public async Task Partial_IsCarried_AsAQuietLevel_AndIsNeverAnActiveSignal()
    {
        var (reconciler, store) = Build();

        await reconciler.ReconcileAsync(Snapshot(T0, ("14", AlarmLevel.Partial)), default);

        var signal = Assert.Single(Events(store));
        Assert.Equal((AlarmLevel.Partial, AlarmLevel.None), (signal.Level, signal.PreviousLevel));
        Assert.False(signal.IsActive);
    }

    [Fact]
    public async Task ASignalOlderThanTheHeldOne_IsDropped()
    {
        var (reconciler, store) = Build();
        await reconciler.ReconcileAsync(Snapshot(T0.AddMinutes(10), ("22", AlarmLevel.Red)), default);
        store.ClearEvents();

        // The «cleared» read of a minute BEFORE the red one arrives late: apply by observed time, not arrival order.
        var changed = await reconciler.ReconcileAsync(Snapshot(T0.AddMinutes(9), ("22", AlarmLevel.None)), default);

        Assert.Equal(0, changed);
        Assert.Equal(AlarmLevel.Red, store.Held["22"].Level);
        Assert.Empty(Events(store));
    }

    [Fact]
    public async Task AUnitAbsentFromTheSnapshot_IsLeftAsItWas_NotClearedByTheSilence()
    {
        var (reconciler, store) = Build();
        await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Red)), default);
        store.ClearEvents();

        var changed = await reconciler.ReconcileAsync(Snapshot(T0.AddMinutes(1), ("31", AlarmLevel.None)), default);

        Assert.Equal(0, changed);
        Assert.Equal(AlarmLevel.Red, store.Held["22"].Level);
    }

    [Fact]
    public async Task ASignalAlreadyInTheInbox_IsNotAppliedAgain()
    {
        var store = new FakeStore { RejectAsDuplicate = true };
        var (reconciler, _) = Build(store);

        var changed = await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Red)), default);

        Assert.Equal(0, changed);
        Assert.Empty(store.Held);
    }

    [Fact]
    public async Task OnlyTheProvidersOwnUnitsAreCompared()
    {
        var store = new FakeStore();
        var (reconciler, _) = Build(store);
        await reconciler.ReconcileAsync(Snapshot(T0, ("22", AlarmLevel.Red)), default);
        store.ClearEvents();

        // A snapshot from another provider reports unit 22 as quiet; it must not clear alerts.in.ua's unit 22.
        var other = new AlarmSnapshot("siren.pp.ua", T0.AddMinutes(1), new Dictionary<string, AlarmLevel> { ["22"] = AlarmLevel.None });
        var changed = await reconciler.ReconcileAsync(other, default);

        Assert.Equal(0, changed);
        Assert.Equal(AlarmLevel.Red, store.Held["22"].Level);
    }

    [Fact]
    public void TheSourceEventId_IsTheSameForTheSameSignal_AndDiffersByEachPart()
    {
        var id = AlarmSignalReconciler.SourceEventId(Provider, "22", AlarmLevel.Red, T0);

        Assert.Equal(id, AlarmSignalReconciler.SourceEventId(Provider, "22", AlarmLevel.Red, T0));
        Assert.NotEqual(id, AlarmSignalReconciler.SourceEventId("siren.pp.ua", "22", AlarmLevel.Red, T0));
        Assert.NotEqual(id, AlarmSignalReconciler.SourceEventId(Provider, "23", AlarmLevel.Red, T0));
        Assert.NotEqual(id, AlarmSignalReconciler.SourceEventId(Provider, "22", AlarmLevel.Yellow, T0));
        Assert.NotEqual(id, AlarmSignalReconciler.SourceEventId(Provider, "22", AlarmLevel.Red, T0.AddSeconds(1)));
        Assert.Equal(32, id.Length);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeStore : IAlarmSignalStore
    {
        public Dictionary<string, RegionAlarmState> Held { get; } = [];

        public List<AlarmSignalInboxEntry> Inbox { get; } = [];

        public bool RejectAsDuplicate { get; set; }

        public void ClearEvents()
        {
            foreach (var state in Held.Values)
                state.ClearDomainEvents();
        }

        public Task<IReadOnlyDictionary<string, RegionAlarmState>> LoadAsync(string provider, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<string, RegionAlarmState>>(Held.Values.Where(s => s.Provider == provider).ToDictionary(s => s.RegionId));

        public Task<bool> SaveAsync(IReadOnlyCollection<RegionAlarmState> changed, IReadOnlyCollection<AlarmSignalInboxEntry> inbox, CancellationToken cancellationToken)
        {
            if (RejectAsDuplicate)
                return Task.FromResult(false);

            foreach (var state in changed)
                Held[state.RegionId] = state;
            Inbox.AddRange(inbox);
            return Task.FromResult(true);
        }
    }
}
