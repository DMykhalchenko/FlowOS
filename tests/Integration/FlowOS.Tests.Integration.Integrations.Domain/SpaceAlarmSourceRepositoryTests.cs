// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Events;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Integrations.Domain;

/// <summary>
/// #10378 — a space's alarm-source choice against a real database: the migration has the table, each space reads back ITS choice and no other
/// (tenant isolation), a change is saved with its event in one commit, and a space that never chose reads as being on the map.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(IntegrationsPostgresCollection.Name)]
public sealed class SpaceAlarmSourceRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"int_alarm_space_{Guid.NewGuid():N}";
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

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task SetAsync(IntegrationsDbContext db, TenantId space, SpaceAlarmSourceMode mode) =>
        await new SetSpaceAlarmSourceHandler(new EfSpaceAlarmSourceRepository(db), new FixedClock())
            .HandleAsync(new SetSpaceAlarmSourceCommand(space, mode, "owner"), default);

    private static async Task<SpaceAlarmSourceMode> GetAsync(IntegrationsDbContext db, TenantId space) =>
        await new GetSpaceAlarmSourceHandler(new EfSpaceAlarmSourceRepository(db)).HandleAsync(new GetSpaceAlarmSourceQuery(space), default);

    [Fact]
    public async Task EachSpaceReadsItsOwnChoice_AndASpaceThatNeverChoseIsOnTheMap()
    {
        var a = TenantId.New();
        var b = TenantId.New();
        var neverChose = TenantId.New();
        await using (var db = Db())
        {
            await SetAsync(db, a, SpaceAlarmSourceMode.Manual);
        }

        await using (var db = Db())
        {
            await SetAsync(db, b, SpaceAlarmSourceMode.Manual);
            await SetAsync(db, b, SpaceAlarmSourceMode.Map);
        }

        await using var read = Db();
        Assert.Equal(SpaceAlarmSourceMode.Manual, await GetAsync(read, a));
        Assert.Equal(SpaceAlarmSourceMode.Map, await GetAsync(read, b));
        Assert.Equal(SpaceAlarmSourceMode.Map, await GetAsync(read, neverChose));
    }

    [Fact]
    public async Task AChange_IsSavedWithItsEventInOneCommit_AndTheMapFirstWritesNothing()
    {
        var space = TenantId.New();
        await using (var db = Db())
        {
            await SetAsync(db, space, SpaceAlarmSourceMode.Map);
        }

        await using (var db = Db())
        {
            Assert.Empty(await db.SpaceAlarmSources.ToListAsync());
            Assert.Empty(await db.Set<OutboxMessage>().ToListAsync());
            await SetAsync(db, space, SpaceAlarmSourceMode.Manual);
        }

        await using var read = Db();
        var stored = await read.SpaceAlarmSources.SingleAsync();
        Assert.Equal((space, SpaceAlarmSourceMode.Manual, Now), (stored.TenantId, stored.Mode, stored.UpdatedAtUtc));
        var message = await read.Set<OutboxMessage>().SingleAsync();
        Assert.Equal(typeof(SpaceAlarmSourceChanged).FullName, message.EventType);
        Assert.Equal(space, message.TenantId);
    }

    [Fact]
    public async Task OnlyTheSpacesOnTheHand_AreListedAsManual()
    {
        var onHand = TenantId.New();
        var backOnMap = TenantId.New();
        var onMap = TenantId.New();
        await using (var db = Db())
        {
            await SetAsync(db, onHand, SpaceAlarmSourceMode.Manual);
            await SetAsync(db, backOnMap, SpaceAlarmSourceMode.Manual);
            await SetAsync(db, backOnMap, SpaceAlarmSourceMode.Map);
            await SetAsync(db, onMap, SpaceAlarmSourceMode.Map);
        }

        await using var read = Db();
        Assert.Equal([onHand], await new EfSpaceAlarmSourceRepository(read).ListManualAsync(default));
    }

    [Fact]
    public async Task TheStateReader_SeparatesRedFromYellow_ByProvider_AndReadsTheManualAlarmsOfSpaces()
    {
        var spaceWithManualAlarm = TenantId.New();
        var spaceWithClearedManual = TenantId.New();
        await using (var db = Db())
        {
            var now = TimeProvider.System.GetUtcNow();
            // red 31, yellow 14, partial 22, clear 27 of the active provider; red 99 of ANOTHER provider; a manual red of one space, and a manual clear of another.
            foreach (var (provider, region, level) in new[]
            {
                ("alerts.in.ua", "31", AlarmLevel.Red), ("alerts.in.ua", "14", AlarmLevel.Yellow), ("alerts.in.ua", "27", AlarmLevel.None), ("alerts.in.ua", "22", AlarmLevel.Partial),
                ("siren.pp.ua", "99", AlarmLevel.Red),
                (EfAlarmStateReader.ManualProvider, spaceWithManualAlarm.Value.ToString(), AlarmLevel.Red),
                (EfAlarmStateReader.ManualProvider, spaceWithClearedManual.Value.ToString(), AlarmLevel.None),
            })
            {
                var state = FlowOS.Modules.Integrations.Domain.Entities.RegionAlarmState.Quiet(provider, region, DateTimeOffset.MinValue);
                state.Apply(level, $"{provider}-{region}", now, now);
                if (level != AlarmLevel.None)
                    db.RegionAlarmStates.Add(state);
                else
                {
                    var red = FlowOS.Modules.Integrations.Domain.Entities.RegionAlarmState.Quiet(provider, region, DateTimeOffset.MinValue);
                    red.Apply(AlarmLevel.Red, $"{provider}-{region}-red", now.AddMinutes(-5), now);
                    red.Apply(AlarmLevel.None, $"{provider}-{region}-clear", now, now);
                    db.RegionAlarmStates.Add(red);
                }
            }

            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var active = await new EfAlarmStateReader(read).ReadAsync("alerts.in.ua", default);

        Assert.Equal(["31"], active.RedRegions);
        Assert.Equal(["14", "22"], active.YellowRegions.Order());
        Assert.Equal([spaceWithManualAlarm.Value], active.ManualRedSpaces);
    }
}
