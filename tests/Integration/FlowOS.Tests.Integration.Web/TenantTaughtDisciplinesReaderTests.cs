// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #8317 — «Із ваших занять»: the disciplines a studio's own classes carry, once each. A draft is not taught yet, a cancelled class is not taught any more,
/// and another studio's classes are not this studio's.
/// </summary>
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class TenantTaughtDisciplinesReaderTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2099, 6, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_taught_disc_test_" + Guid.NewGuid().ToString("N");
    private DbContextOptions<SchedulingDbContext> _options = default!;

    public async Task InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _options = new DbContextOptionsBuilder<SchedulingDbContext>().UseNpgsql(_postgres.GetConnectionString(_databaseName)).Options;
        await using var ctx = new SchedulingDbContext(_options);
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static ScheduleSlot Slot(TenantId tenant, string discipline, int day, bool open = true)
    {
        var start = Start.AddDays(day);
        var slot = ScheduleSlot.Create(tenant, "Class", new TimeRange(start, start.AddMinutes(60)), 10, discipline, null, null, location: "Hall");
        if (open)
            slot.OpenBooking(location: "Hall", nowUtc: Start.AddDays(-30));
        return slot;
    }

    [Fact]
    public async Task GetAsync_ListsEachDisciplineOnce_ForThisStudioOnly_WithoutDraftsAndCancelled()
    {
        var mine = new TenantId(Guid.NewGuid());
        var other = new TenantId(Guid.NewGuid());
        var cancelled = Slot(mine, "pilates", 3);
        cancelled.Cancel("test", Start.AddDays(-1));

        await using (var ctx = new SchedulingDbContext(_options))
        {
            ctx.Set<ScheduleSlot>().AddRange(
                Slot(mine, "Hatha", 1), Slot(mine, "Hatha", 2), Slot(mine, "Vinyasa", 4),
                Slot(mine, "Yin", 5, open: false), cancelled, Slot(other, "Barre", 1));
            await ctx.SaveChangesAsync();
        }

        await using var read = new SchedulingDbContext(_options);
        var names = await new TenantTaughtDisciplinesReader(read).GetAsync(mine, CancellationToken.None);

        Assert.Equal(["Hatha", "Vinyasa"], names);
    }
}
