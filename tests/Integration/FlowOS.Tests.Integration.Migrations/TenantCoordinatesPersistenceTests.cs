using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #3536, following #3532/#3535. Tenant's `double? Latitude/Longitude` became an optional
// GeoCoordinates COMPLEX PROPERTY over the same two columns — a domain-only change, no migration.
//
// Nothing exercised the READ side of that, and unit tests structurally cannot: the aggregate never
// sees the database. Neither could staging — `platform.tenants` there holds one row and it HAS
// coordinates, so the NULL path is not covered by the one environment running real data either.
//
// The reason this is worth a container test rather than an eyeball is the SHAPE of the failure, not
// its likelihood. `(0, 0)` is a perfectly valid coordinate. If an optional complex property ever
// materialised as a zero-valued struct instead of null, nothing would throw and nothing would log —
// every studio that has never had an address suggestion picked would quietly appear in the Gulf of
// Guinea. That is the null-meridian hazard the comment deleted from Tenant.cs described, moved from
// the domain into the mapping, where no domain test can reach it.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TenantCoordinatesPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_tenant_coordinates_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static Tenant NewTenant(TenantId id, string slug) => Tenant.Create(id, "Studio " + slug, slug);

    // The legacy row, produced the way production produced it: columns set to NULL by SQL, not by the
    // write path under test. A test that only reads back what EF itself just wrote would agree with
    // EF about its own convention and prove nothing about a row that predates the change.
    [Fact]
    public async Task RowWithNullCoordinateColumns_ReadsBackAsNull_NotZeroZero()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.Add(NewTenant(id, "null-coords"));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync(
                "UPDATE platform.tenants SET latitude = NULL, longitude = NULL WHERE id = {0}", id.Value);
        }

        await using (var read = new PlatformDbContext(Options()))
        {
            var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

            Assert.Null(reloaded.Coordinates);
        }
    }

    // The other direction of the same distinction, and the one that makes the pair of tests mean
    // something: a row that really is at the origin must read as (0, 0) and NOT as null. Without it,
    // a mapping that turned every zero into null would satisfy the NULL test above while quietly
    // discarding a legitimate — if rare — position. null and (0, 0) are different facts; each test
    // pins one of them, and neither can stand for the other.
    [Fact]
    public async Task RowAtTheOrigin_ReadsBackAsZeroPair_NotNull()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.Add(NewTenant(id, "origin-coords"));
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            await ctx.Database.ExecuteSqlRawAsync(
                "UPDATE platform.tenants SET latitude = 0, longitude = 0 WHERE id = {0}", id.Value);
        }

        await using (var read = new PlatformDbContext(Options()))
        {
            var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

            Assert.Equal(new GeoCoordinates(0, 0), reloaded.Coordinates);
        }
    }

    // The mirror. Without it, a mapping that read every row as null would pass the test above while
    // losing every coordinate in the database — a negative result proves nothing until a
    // should-succeed control passes beside it.
    [Fact]
    public async Task RowWithRealCoordinates_RoundTripsToTheSamePair()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());
        var coordinates = GeoCoordinates.Create(50.4727921, 30.50806);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var tenant = NewTenant(id, "real-coords");
            tenant.UpdateStudioSettings(
                "test", "вул. Хрещатик, 1", "Київ", null, null, "Europe/Kyiv", coordinates, DateTimeOffset.UtcNow);
            ctx.Tenants.Add(tenant);
            await ctx.SaveChangesAsync();
        }

        await using (var read = new PlatformDbContext(Options()))
        {
            var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

            Assert.Equal(coordinates, reloaded.Coordinates);
        }
    }

    // The mapping's whole justification is that the pair stays TWO PLAIN COLUMNS, so #3519's
    // migration still describes the table and none was needed. If a later change quietly turned it
    // into an owned entity or a JSON document, the tests above would still pass while the schema had
    // moved underneath them — and the first sign would be a failed deploy, not a failed test.
    //
    // Nullability is asserted with the names, not left implied: `NOT NULL DEFAULT 0` would satisfy a
    // name-only check while putting the null meridian into the SCHEMA — every address-less studio
    // stored at the origin before EF ever sees the row, which no amount of mapping care could undo.
    [Fact]
    public async Task CoordinatesAreStoredAsTwoPlainNullableColumns()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var columns = await ctx.Database
                .SqlQueryRaw<string>(
                    "SELECT column_name || ':' || data_type || ':' || is_nullable AS \"Value\" " +
                    "FROM information_schema.columns " +
                    "WHERE table_schema = 'platform' AND table_name = 'tenants' " +
                    "AND column_name IN ('latitude', 'longitude') ORDER BY column_name")
                .ToListAsync();

            Assert.Equal(
                ["latitude:double precision:YES", "longitude:double precision:YES"],
                columns);
        }
    }
}
