// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// DEC-380 — a row written BEFORE the host could set a minimum keeps refusing exactly what it refused: one step of 30 minutes, not the 60 a form pre-fills for a new
// hall. The row is inserted at the schema of the previous migration and then migrated, which is the only way to see the backfill.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentalTermsMinimumMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261018072424_AddEveningWindow";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_minimum_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ARowFromBeforeTheMinimum_KeepsTheStep()
    {
        var id = Guid.NewGuid();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await ctx.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO leasing.rental_terms
                    (id, tenant_id, hour_price_kopecks, evening_price_kopecks, evening_from, confirmation, free_cancel_hours,
                     is_rentable, updated_at, free_for_actor_ids)
                VALUES ({id}, {Guid.NewGuid()}, 10000, 20000, '18:00', 0, 24, true, now(), ARRAY[]::uuid[])
                """);
        }

        await using (var ctx = new LeasingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new LeasingDbContext(Options());
        var terms = await read.RentalTerms.AsNoTracking().SingleAsync(t => t.Id == new RentalTermsId(id));

        Assert.Equal(RentalTerms.StepMinutes, terms.MinimumMinutes);
    }
}
