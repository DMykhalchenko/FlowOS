// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Leasing.Domain;

// DEC-381 — the rules of renting move to the studio's row. Rows are inserted at the schema of the previous migration and then migrated, the only way to see a data move.
// A studio with hall rows and no row of its own gets one, made from the hall offered FIRST and NOT for rent; a studio that has its row, or only that, is left alone; nothing is deleted.
[Trait("Category", "RequiresContainer")]
[Collection(LeasingPostgresCollection.Name)]
public sealed class RentalRulesMoveMigrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string PreviousMigration = "20261026132551_AddOwnScheduleWins";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"leasing_rules_move_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<LeasingDbContext> Options() =>
        new DbContextOptionsBuilder<LeasingDbContext>().UseNpgsql(_connectionString).Options;

    private static Task Insert(LeasingDbContext ctx, Guid studio, Guid? hall, int confirmation, int freeCancel, long hourPrice, string? rentableSince, bool rentable, string updatedAt) =>
        ctx.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO leasing.rental_terms
                (id, tenant_id, hall_id, hour_price_kopecks, evening_price_kopecks, evening_from, confirmation, free_cancel_hours,
                 is_rentable, rentable_since, updated_at, free_for_actor_ids)
            VALUES ({Guid.NewGuid()}, {studio}, {hall}, {hourPrice}, {hourPrice + 10000}, '18:00', {confirmation}, {freeCancel},
                    {rentable}, {rentableSince}::timestamptz, {updatedAt}::timestamptz, ARRAY[]::uuid[])
            """);

    [Fact]
    public async Task AStudioWithOnlyHallRows_GetsItsOwnRow_FromTheHallOfferedFirst_AndNotForRent()
    {
        var studio = Guid.NewGuid();
        var firstHall = Guid.NewGuid();
        var laterHall = Guid.NewGuid();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            // Offered second, with other rules and a lower price — written first in time, so a naive «first row» would pick it.
            await Insert(ctx, studio, laterHall, confirmation: 0, freeCancel: 6, hourPrice: 20_000, rentableSince: "2026-10-20T10:00:00Z", rentable: true, updatedAt: "2026-10-01T10:00:00Z");
            await Insert(ctx, studio, firstHall, confirmation: 1, freeCancel: 48, hourPrice: 35_000, rentableSince: "2026-10-10T10:00:00Z", rentable: true, updatedAt: "2026-10-05T10:00:00Z");
        }

        await using (var ctx = new LeasingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new LeasingDbContext(Options());
        var rows = await read.RentalTerms.AsNoTracking().Where(t => t.TenantId == new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(studio)).ToListAsync();

        var studioRow = Assert.Single(rows, t => t.HallId is null);
        Assert.Equal(ConfirmationMode.Auto, studioRow.Confirmation);
        Assert.Equal(48, studioRow.FreeCancelHours);
        Assert.Equal(35_000, studioRow.HourPriceKopecks);
        Assert.False(studioRow.IsRentable);
        Assert.Null(studioRow.RentableSince);
        Assert.Equal(2, rows.Count(t => t.HallId is not null));
        Assert.Contains(rows, t => t.HallId == laterHall && t.FreeCancelHours == 6 && t.IsRentable);
    }

    [Fact]
    public async Task AStudioThatHasItsRow_OrOnlyThatRow_IsLeftAlone()
    {
        var withBoth = Guid.NewGuid();
        var onlyStudio = Guid.NewGuid();

        await using (var ctx = new LeasingDbContext(Options()))
        {
            await ctx.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await Insert(ctx, withBoth, null, confirmation: 0, freeCancel: 24, hourPrice: 10_000, rentableSince: null, rentable: false, updatedAt: "2026-10-01T10:00:00Z");
            await Insert(ctx, withBoth, Guid.NewGuid(), confirmation: 1, freeCancel: 6, hourPrice: 30_000, rentableSince: "2026-10-10T10:00:00Z", rentable: true, updatedAt: "2026-10-05T10:00:00Z");
            await Insert(ctx, onlyStudio, null, confirmation: 0, freeCancel: 24, hourPrice: 10_000, rentableSince: null, rentable: true, updatedAt: "2026-10-01T10:00:00Z");
        }

        await using (var ctx = new LeasingDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new LeasingDbContext(Options());
        Assert.Equal(2, await read.RentalTerms.AsNoTracking().CountAsync(t => t.TenantId == new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(withBoth)));
        Assert.Equal(1, await read.RentalTerms.AsNoTracking().CountAsync(t => t.TenantId == new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(onlyStudio)));
        Assert.Equal(24, (await read.RentalTerms.AsNoTracking().SingleAsync(t => t.TenantId == new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(withBoth) && t.HallId == null)).FreeCancelHours);
    }
}
