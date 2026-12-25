// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// «Шукаю зал» (#12320 layer 9) against real PostgreSQL: one notice per request is held by the unique index, and the loser of a race must not
// poison the scope the match service goes on to tell the next teacher in.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class HallSeekNoticePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Sent = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Told = Sent.AddHours(1);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_notice_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new LeasingDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static HallSeekRequest NewRequest() =>
        HallSeekRequest.Publish(
            PlatformActorId.New(),
            new HallSeekWhen(HallSeekDays.Tuesday, HallSeekPartsOfDay.None, new TimeOnly(19, 0)),
            new HallSeekPlace("kyiv", null),
            HallSeekDuration.TwoHours,
            HallSeekArrangement.Regular,
            45000,
            12,
            [],
            null,
            Sent);

    [Fact]
    public async Task ALostRace_DoesNotKeepTheLoserTracked_SoTheNextTeacherIsStillTold()
    {
        var first = NewRequest();
        var second = NewRequest();
        await using (var seed = new LeasingDbContext(Options()))
        {
            seed.HallSeekRequests.AddRange(first, second);
            await seed.SaveChangesAsync();
        }

        await using var db = new LeasingDbContext(Options());
        var repo = new HallSeekNoticeRepository(db);
        var hall = Guid.NewGuid();

        await repo.AddAsync(HallSeekNotice.Tell(first, hall, HallSeekNoticeTrigger.HallOpened, Told), default);
        Assert.True(await repo.TrySaveAsync(default));

        await repo.AddAsync(HallSeekNotice.Tell(first, hall, HallSeekNoticeTrigger.WindowFreed, Told), default);
        Assert.False(await repo.TrySaveAsync(default));

        await repo.AddAsync(HallSeekNotice.Tell(second, hall, HallSeekNoticeTrigger.HallOpened, Told), default);
        Assert.True(await repo.TrySaveAsync(default));

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(2, await read.HallSeekNotices.CountAsync());
    }
}
