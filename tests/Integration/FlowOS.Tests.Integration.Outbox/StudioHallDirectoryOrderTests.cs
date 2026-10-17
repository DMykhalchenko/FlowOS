// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Leasing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

/// <summary>#7876 / DEC-362 B-3 — the rentable-halls quota keeps the halls longest in use, so the directory it reads lists them oldest
/// first, and a rename never moves a hall in that order.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class StudioHallDirectoryOrderTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public StudioHallDirectoryOrderTests(OutboxFixture db) => _db = db;

    private SchedulingDbContext Db() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private async Task<Hall> AddHallAsync(TenantId tenant, string name)
    {
        // Hall.Create stamps the clock; a pause keeps two halls from sharing a tick on a fast machine.
        await Task.Delay(5);
        var hall = Hall.Create(tenant, name, 10);
        await using var db = Db();
        db.Halls.Add(hall);
        await db.SaveChangesAsync();
        return hall;
    }

    private async Task<IReadOnlyList<Guid>> DirectoryAsync(TenantId tenant)
    {
        await using var db = Db();
        return await new StudioHallDirectory(new HallRepository(db)).ListHallIdsAsync(tenant, CancellationToken.None);
    }

    [Fact]
    public async Task HallsAreListedOldestFirst_NotByName()
    {
        var studio = TenantId.New();
        var oldest = await AddHallAsync(studio, "Zal Z");
        var middle = await AddHallAsync(studio, "Zal M");
        var newest = await AddHallAsync(studio, "Zal A");

        Assert.Equal([oldest.Id.Value, middle.Id.Value, newest.Id.Value], await DirectoryAsync(studio));
    }

    [Fact]
    public async Task RenamingAHall_DoesNotMoveItInTheOrder()
    {
        var studio = TenantId.New();
        var first = await AddHallAsync(studio, "Big");
        var second = await AddHallAsync(studio, "Small");
        var before = await DirectoryAsync(studio);

        await using (var db = Db())
        {
            var hall = await db.Halls.SingleAsync(h => h.Id == first.Id);
            hall.Update("Zzz renamed to sort last", hall.Capacity, null, null);
            await db.SaveChangesAsync();
        }

        Assert.Equal([first.Id.Value, second.Id.Value], before);
        Assert.Equal(before, await DirectoryAsync(studio));
    }

    [Fact]
    public async Task ACreationTimeIsStoredOnce_AndAnotherStudiosHallsAreNotListed()
    {
        var studio = TenantId.New();
        var mine = await AddHallAsync(studio, "Mine");
        await AddHallAsync(TenantId.New(), "Theirs");

        await using var db = Db();
        var stored = await db.Halls.AsNoTracking().SingleAsync(h => h.Id == mine.Id);

        Assert.Equal(mine.CreatedAtUtc.UtcDateTime, stored.CreatedAtUtc.UtcDateTime, TimeSpan.FromMilliseconds(1));
        Assert.True(stored.CreatedAtUtc > DateTimeOffset.UtcNow.AddMinutes(-5));
        Assert.Equal([mine.Id.Value], await DirectoryAsync(studio));
    }
}
