// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// #7981 / DEC-284 D28-E1 — a row written BEFORE the evening became a window must price exactly as it did. The old rule charged the
// evening rate from EveningFrom to midnight, so the migration gives such a row an end of 24:00, not the 22:00 a new row is offered.
// The row is inserted at the schema of the previous migration and then migrated, which is the only way to see the backfill.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentalTermsEveningWindowMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261017102749_AddRentalHours";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_evening_window_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ARowFromBeforeTheWindow_KeepsItsPrice_BecauseItsEveningRunsToMidnight()
    {
        var id = Guid.NewGuid();
        var landlord = Guid.NewGuid();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await ctx.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO leasing.rental_terms
                    (id, tenant_id, hour_price_kopecks, evening_price_kopecks, evening_from, confirmation, free_cancel_hours,
                     is_rentable, updated_at, free_for_actor_ids)
                VALUES ({id}, {landlord}, 10000, 20000, '17:00', 0, 24, true, now(), ARRAY[]::uuid[])
                """);
        }

        await using (var ctx = new LeasingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new LeasingDbContext(Options());
        var terms = await read.RentalTerms.AsNoTracking().SingleAsync(t => t.Id == new RentalTermsId(id));

        Assert.Equal(RentalHours.MinutesInDay, terms.EveningToMinutes);
        Assert.False(terms.WeekendAllDayEvening);

        // 23:00–24:00 was an evening hour under the old rule and still is; the new default of 22:00 would have made it a day hour.
        var kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");
        var start = new DateTimeOffset(new DateTime(2026, 10, 14, 23, 0, 0), kyiv.GetUtcOffset(new DateTime(2026, 10, 14, 23, 0, 0)));
        Assert.Equal(20_000, terms.PriceOf(start, start.AddHours(1), kyiv));
    }
}
