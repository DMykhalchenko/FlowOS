// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

/// <summary>
/// #10378 layer 1 — the held region state, the inbox and the outbox against a real database. A fake store cannot show that the new tables
/// exist in the migration, that a duplicate inbox entry rolls back the WHOLE batch, or that the event leaves in the same transaction as the state.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(IntegrationsPostgresCollection.Name)]
public sealed class AlarmSignalStoreTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"int_alarm_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = Db();
        await ctx.Database.MigrateAsync();
        await FlowOS.Tests.TestKit.OutboxSchema.EnsureCreatedAsync(_connectionString);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private IntegrationsDbContext Db() =>
        new(new DbContextOptionsBuilder<IntegrationsDbContext>()
            .UseNpgsql(_connectionString)
            .AddInterceptors(new DomainEventOutboxInterceptor(TimeProvider.System))
            .Options);

    private static AlarmSnapshot Snapshot(DateTimeOffset at, params (string Region, AlarmLevel Level)[] levels) =>
        new("alerts.in.ua", at, levels.ToDictionary(l => l.Region, l => l.Level));

    private static async Task<int> ReconcileAsync(IntegrationsDbContext db, AlarmSnapshot snapshot) =>
        await new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System).ReconcileAsync(snapshot, default);

    [Fact]
    public async Task ARedUnit_IsStored_WithItsInboxEntry_AndItsEventInTheSameCommit()
    {
        await using (var db = Db())
            Assert.Equal(1, await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red), ("31", AlarmLevel.None))));

        await using var read = Db();
        var state = await read.RegionAlarmStates.SingleAsync();
        Assert.Equal(("alerts.in.ua", "22", AlarmLevel.Red, T0), (state.Provider, state.RegionId, state.Level, state.ObservedAtUtc));
        Assert.Single(await read.AlarmSignalInbox.ToListAsync());

        var message = await read.Set<OutboxMessage>().SingleAsync();
        Assert.Equal(typeof(RegionAlarmChanged).FullName, message.EventType);
        Assert.Null(message.TenantId); // a platform fact, owned by no studio
        Assert.Contains("\"RegionId\":\"22\"", message.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUnchangedSnapshot_WritesNothingMore()
    {
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red)));

        await using (var db = Db())
            Assert.Equal(0, await ReconcileAsync(db, Snapshot(T0.AddSeconds(15), ("22", AlarmLevel.Red))));

        await using var read = Db();
        Assert.Single(await read.Set<OutboxMessage>().ToListAsync());
        Assert.Single(await read.AlarmSignalInbox.ToListAsync());
    }

    [Fact]
    public async Task ARedUnitClearing_UpdatesTheHeldState_AndWritesASecondEvent()
    {
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red)));
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0.AddMinutes(25), ("22", AlarmLevel.None)));

        await using var read = Db();
        Assert.Equal(AlarmLevel.None, (await read.RegionAlarmStates.SingleAsync()).Level);
        Assert.Equal(2, await read.Set<OutboxMessage>().CountAsync());
    }

    [Fact]
    public async Task ADuplicateInboxEntry_RollsBackTheWholeBatch_StateAndEventIncluded()
    {
        var id = AlarmSignalReconciler.SourceEventId("alerts.in.ua", "22", AlarmLevel.Red, T0);
        await using (var db = Db())
        {
            db.AlarmSignalInbox.Add(new AlarmSignalInboxEntry(id, T0));
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            // Another instance already took this very signal: the same (provider, region, level, observed time).
            Assert.Equal(0, await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red))));
        }

        await using var read = Db();
        Assert.Empty(await read.RegionAlarmStates.ToListAsync());
        Assert.Empty(await read.Set<OutboxMessage>().ToListAsync());
    }

    [Fact]
    public async Task TwoInstancesChangingTheSameUnit_TheSecondLoses_AndItsEventIsNotWritten()
    {
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red)));

        // Both instances read «Red», both see the provider say «clear» (at different observed times, so different inbox ids).
        await using var first = Db();
        await using var second = Db();
        var firstStore = new EfAlarmSignalStore(first);
        var secondStore = new EfAlarmSignalStore(second);
        var firstState = (await firstStore.LoadAsync("alerts.in.ua", default))["22"];
        var secondState = (await secondStore.LoadAsync("alerts.in.ua", default))["22"];
        firstState.Apply(AlarmLevel.None, "e1", T0.AddMinutes(20), T0.AddMinutes(20));
        secondState.Apply(AlarmLevel.None, "e2", T0.AddMinutes(21), T0.AddMinutes(21));

        Assert.True(await firstStore.SaveAsync([firstState], [new AlarmSignalInboxEntry("e1", T0)], default));
        Assert.False(await secondStore.SaveAsync([secondState], [new AlarmSignalInboxEntry("e2", T0)], default));

        await using var read = Db();
        Assert.Equal(2, await read.Set<OutboxMessage>().CountAsync()); // the Red, and the first instance's clear — not the loser's
        Assert.Equal(T0.AddMinutes(20), (await read.RegionAlarmStates.SingleAsync()).ObservedAtUtc);
    }

    [Fact]
    public async Task EachProvidersUnitsAreHeldApart()
    {
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red)));
        await using (var db = Db())
            await new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System)
                .ReconcileAsync(new AlarmSnapshot("siren.pp.ua", T0.AddMinutes(1), new Dictionary<string, AlarmLevel> { ["22"] = AlarmLevel.None }), default);

        await using var read = Db();
        var state = await read.RegionAlarmStates.SingleAsync();
        Assert.Equal(("alerts.in.ua", AlarmLevel.Red), (state.Provider, state.Level));
    }

    [Fact]
    public async Task AManualAlarm_IsStoredWithTheNameOfWhoAnnouncedIt_AndReadBackForThatSpaceOnly()
    {
        var space = TenantId.New();
        var other = TenantId.New();
        await using (var db = Db())
            await new AnnounceSpaceAlarmHandler(new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System), TimeProvider.System)
                .HandleAsync(new AnnounceSpaceAlarmCommand(space, true, "Олена Коваль"), default);

        await using var read = Db();
        var reader = new EfAlarmStateReader(read);
        var manual = await reader.ReadManualAsync(space, default);
        Assert.Equal("Олена Коваль", manual?.ActorName);
        Assert.Null(await reader.ReadManualAsync(other, default));
        Assert.Equal([space.Value], (await reader.ReadAsync("alerts.in.ua", default)).ManualRedSpaces);
    }

    [Fact]
    public async Task TheAllClear_EndsTheManualAlarm_AndTheMapsClearDoesNot()
    {
        var space = TenantId.New();
        await using (var db = Db())
            await new AnnounceSpaceAlarmHandler(new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System), TimeProvider.System)
                .HandleAsync(new AnnounceSpaceAlarmCommand(space, true, "Олена Коваль"), default);
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0, ("22", AlarmLevel.Red)));
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0.AddMinutes(25), ("22", AlarmLevel.None)));

        await using (var read = Db())
            Assert.NotNull(await new EfAlarmStateReader(read).ReadManualAsync(space, default));

        await using (var db = Db())
            await new AnnounceSpaceAlarmHandler(new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System), TimeProvider.System)
                .HandleAsync(new AnnounceSpaceAlarmCommand(space, false, "Олена Коваль"), default);

        await using var after = Db();
        Assert.Null(await new EfAlarmStateReader(after).ReadManualAsync(space, default));
    }

    [Fact]
    public async Task TheHostsEnd_IsReadBack_WithTheAgeOfTheRedRegion_AndEndsAManualAlarmToo()
    {
        var space = TenantId.New();
        await using (var db = Db())
            await new AnnounceSpaceAlarmHandler(new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System), TimeProvider.System)
                .HandleAsync(new AnnounceSpaceAlarmCommand(space, true, "Олена Коваль"), default);
        await using (var db = Db())
            await ReconcileAsync(db, Snapshot(T0, ("31", AlarmLevel.Red)));
        await using (var db = Db())
            await new EndSpaceAlarmHandler(new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System), TimeProvider.System)
                .HandleAsync(new EndSpaceAlarmCommand(space, "Олена Коваль"), default);

        await using var read = Db();
        var reader = new EfAlarmStateReader(read);
        var state = await reader.ReadAsync("alerts.in.ua", default);
        Assert.Null(await reader.ReadManualAsync(space, default));
        Assert.Empty(state.ManualRedSpaces);
        Assert.Equal(T0, state.RedSinceOrEmpty["31"]);
        Assert.True(state.HostEndedOrEmpty[space.Value] > T0);
    }

    [Fact]
    public async Task ASecondEnd_OfALaterAlarm_MovesTheMarker()
    {
        var space = TenantId.New();
        async Task EndAsync()
        {
            await using var db = Db();
            await new EndSpaceAlarmHandler(new AlarmSignalReconciler(new EfAlarmSignalStore(db), TimeProvider.System), TimeProvider.System)
                .HandleAsync(new EndSpaceAlarmCommand(space, "Олена Коваль"), default);
        }

        await EndAsync();
        await using var first = Db();
        var firstAt = (await new EfAlarmStateReader(first).ReadAsync("alerts.in.ua", default)).HostEndedOrEmpty[space.Value];

        await Task.Delay(20);
        await EndAsync();

        await using var second = Db();
        Assert.True((await new EfAlarmStateReader(second).ReadAsync("alerts.in.ua", default)).HostEndedOrEmpty[space.Value] > firstAt);
    }
}
