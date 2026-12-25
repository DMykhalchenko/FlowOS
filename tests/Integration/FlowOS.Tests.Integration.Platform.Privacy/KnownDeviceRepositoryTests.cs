// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.KnownDevices;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>
/// #12717 / DEC-337 item 5 — the two deletions of a known device, run against a REAL database because both are set-based
/// <c>ExecuteDelete</c> queries a substituted repository cannot prove: the 90 days after last_seen, and every device of one person.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class KnownDeviceRepositoryTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"platform_known_devices_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var db = Db();
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private PlatformDbContext Db() => new(
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options);

    private static KnownDevice Seen(PlatformActorId actor, string id, DateTimeOffset lastSeen)
    {
        var device = KnownDevice.Register(actor, id, "Chrome · Windows", SignInWay.Phone, lastSeen);
        return device;
    }

    [Fact]
    public async Task TheSweep_DeletesWhatWasLastSeenNinetyDaysAgoOrEarlier_AndKeepsTheRest()
    {
        var actor = PlatformActorId.New();
        await using var db = Db();
        var repository = new KnownDeviceRepository(db);
        await repository.AddAsync(Seen(actor, "old", Now - KnownDevice.Retention), CancellationToken.None);
        await repository.AddAsync(Seen(actor, "older", Now - KnownDevice.Retention - TimeSpan.FromDays(30)), CancellationToken.None);
        await repository.AddAsync(Seen(actor, "just-inside", Now - KnownDevice.Retention + TimeSpan.FromSeconds(1)), CancellationToken.None);
        await repository.AddAsync(Seen(actor, "today", Now), CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        var deleted = await repository.DeleteLastSeenAtOrBeforeAsync(Now - KnownDevice.Retention, CancellationToken.None);

        Assert.Equal(2, deleted);
        await using var read = Db();
        var left = await read.Set<KnownDevice>().Select(d => d.DeviceHash).ToListAsync();
        Assert.Equal(2, left.Count);
        Assert.Contains(KnownDevice.HashOf("just-inside"), left);
        Assert.Contains(KnownDevice.HashOf("today"), left);
    }

    [Fact]
    public async Task ARepeatSignIn_KeepsTheDeviceAliveAcrossTheSweep()
    {
        var actor = PlatformActorId.New();
        await using var db = Db();
        var repository = new KnownDeviceRepository(db);
        var device = Seen(actor, "phone", Now - TimeSpan.FromDays(200));
        await repository.AddAsync(device, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        var found = await repository.FindAsync(actor, KnownDevice.HashOf("phone"), CancellationToken.None);
        found!.Touch("Chrome · Windows", SignInWay.Phone, Now - TimeSpan.FromDays(10));
        await repository.SaveChangesAsync(CancellationToken.None);

        Assert.Equal(0, await repository.DeleteLastSeenAtOrBeforeAsync(Now - KnownDevice.Retention, CancellationToken.None));
    }

    [Fact]
    public async Task DeletingAnAccount_RemovesEveryDeviceOfThatPerson_AndNobodyElses()
    {
        var gone = PlatformActorId.New();
        var kept = PlatformActorId.New();
        await using var db = Db();
        var repository = new KnownDeviceRepository(db);
        await repository.AddAsync(Seen(gone, "a", Now), CancellationToken.None);
        await repository.AddAsync(Seen(gone, "b", Now), CancellationToken.None);
        await repository.AddAsync(Seen(kept, "a", Now), CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        var deleted = await repository.DeleteAllForActorAsync(gone, CancellationToken.None);

        Assert.Equal(2, deleted);
        Assert.False(await repository.AnyAsync(gone, CancellationToken.None));
        Assert.True(await repository.AnyAsync(kept, CancellationToken.None));
    }

    [Fact]
    public async Task TheSameDeviceOfTheSamePerson_IsOneRow_ButTwoPeopleMaySeeTheSameDevice()
    {
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        await using var db = Db();
        var repository = new KnownDeviceRepository(db);
        await repository.AddAsync(Seen(first, "shared-browser", Now), CancellationToken.None);
        await repository.AddAsync(Seen(second, "shared-browser", Now), CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);

        await repository.AddAsync(Seen(first, "shared-browser", Now), CancellationToken.None);

        await Assert.ThrowsAsync<DbUpdateException>(() => repository.SaveChangesAsync(CancellationToken.None));
    }
}
