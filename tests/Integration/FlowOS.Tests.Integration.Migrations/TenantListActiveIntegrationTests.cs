using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Tenants;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #3610 — the public studio directory's candidate window (ListActiveAsync). The listability filter
// downstream only matters if the candidate set is already Active-only: a Suspended or Deactivated
// tenant reaching the directory would be listed regardless of published content or open classes.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TenantListActiveIntegrationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_tenant_list_active_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    // Should-succeed control alongside the refusal: Active is asserted present BY NAME, not merely
    // inferred from a count, and Suspended/Deactivated are asserted absent — a query that returned
    // nothing at all would satisfy "excludes suspended" without proving it includes anything real.
    [Fact]
    public async Task ListActiveAsync_ReturnsOnlyActiveTenants()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var active = Tenant.Create(new TenantId(Guid.NewGuid()), "Active Studio", "active-studio");
        var suspended = Tenant.Create(new TenantId(Guid.NewGuid()), "Suspended Studio", "suspended-studio");
        suspended.Suspend("owner", "suspended for test", DateTimeOffset.UtcNow);
        var deactivated = Tenant.Create(new TenantId(Guid.NewGuid()), "Deactivated Studio", "deactivated-studio");
        deactivated.Deactivate("owner", "deactivated for test", DateTimeOffset.UtcNow);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.AddRange(active, suspended, deactivated);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var repo = new TenantRepository(ctx);
            var (items, total) = await repo.ListActiveAsync(0, 10, CancellationToken.None);

            Assert.Equal(1, total);
            Assert.Single(items);
            Assert.Equal(active.Id, items[0].Id);
        }
    }

    [Fact]
    public async Task ListActiveAsync_SkipAndTake_PageThroughActiveTenantsByName()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var a = Tenant.Create(new TenantId(Guid.NewGuid()), "Alpha Studio", "alpha-studio");
        var b = Tenant.Create(new TenantId(Guid.NewGuid()), "Bravo Studio", "bravo-studio");
        var c = Tenant.Create(new TenantId(Guid.NewGuid()), "Charlie Studio", "charlie-studio");

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.AddRange(a, b, c);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var repo = new TenantRepository(ctx);
            var (page1, total1) = await repo.ListActiveAsync(0, 2, CancellationToken.None);
            var (page2, total2) = await repo.ListActiveAsync(2, 2, CancellationToken.None);

            Assert.Equal(3, total1);
            Assert.Equal(3, total2);
            Assert.Equal(["Alpha Studio", "Bravo Studio"], page1.Select(t => t.Name));
            Assert.Equal(["Charlie Studio"], page2.Select(t => t.Name));
        }
    }

    // #3888 — the catalog's location filter narrows this candidate window by an exact,
    // trimmed/ordinal-ignore-case match on AddressLocality before the listability filter ever runs.
    [Fact]
    public async Task ListActiveAsync_WithAddressLocality_MatchesTrimmedCaseInsensitive_AndExcludesOtherLocalities()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var kyiv = Tenant.Create(new TenantId(Guid.NewGuid()), "Kyiv Studio", "kyiv-studio");
        kyiv.UpdateStudioSettings("owner", "1 Khreshchatyk St", "Kyiv", null, null, "UTC", null, DateTimeOffset.UtcNow);
        var lviv = Tenant.Create(new TenantId(Guid.NewGuid()), "Lviv Studio", "lviv-studio");
        lviv.UpdateStudioSettings("owner", "1 Rynok Sq", "Lviv", null, null, "UTC", null, DateTimeOffset.UtcNow);
        var noLocality = Tenant.Create(new TenantId(Guid.NewGuid()), "No Locality Studio", "no-locality-studio");

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.AddRange(kyiv, lviv, noLocality);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var repo = new TenantRepository(ctx);
            // Trimmed and ordinal-ignore-case on purpose: AddressLocality is owner-typed free text
            // (Studio Settings), and the filter must match what a visitor picks from the dropdown, not
            // require the exact original casing/whitespace.
            var (items, total) = await repo.ListActiveAsync(0, 10, CancellationToken.None, addressLocality: "  kyiv  ");

            Assert.Equal(1, total);
            Assert.Equal(kyiv.Id, Assert.Single(items).Id);
        }
    }

    // #3521 — near-me's candidate set. The invariant under test: excludes Suspended (even with
    // coordinates) and excludes coordinate-less (even Active) — both must hold against the real
    // nullable-complex-property mapping, not just against an in-memory fake.
    [Fact]
    public async Task ListActiveWithCoordinatesAsync_ReturnsOnlyActiveTenantsWithCoordinates()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var withCoordinates = Tenant.Create(new TenantId(Guid.NewGuid()), "Located Studio", "located-studio");
        withCoordinates.UpdateStudioSettings(
            "owner", "1 Khreshchatyk St", "Kyiv", null, null, "UTC",
            GeoCoordinates.Create(50.4501, 30.5234), DateTimeOffset.UtcNow);

        var noCoordinates = Tenant.Create(new TenantId(Guid.NewGuid()), "Unlocated Studio", "unlocated-studio");
        noCoordinates.UpdateStudioSettings("owner", "1 Rynok Sq", "Lviv", null, null, "UTC", null, DateTimeOffset.UtcNow);

        var suspendedWithCoordinates = Tenant.Create(new TenantId(Guid.NewGuid()), "Suspended Studio", "suspended-studio-2");
        suspendedWithCoordinates.UpdateStudioSettings(
            "owner", "1 Test St", "Kyiv", null, null, "UTC",
            GeoCoordinates.Create(50.46, 30.53), DateTimeOffset.UtcNow);
        suspendedWithCoordinates.Suspend("owner", "suspended for test", DateTimeOffset.UtcNow);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.AddRange(withCoordinates, noCoordinates, suspendedWithCoordinates);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var repo = new TenantRepository(ctx);
            var items = await repo.ListActiveWithCoordinatesAsync(CancellationToken.None);

            var result = Assert.Single(items);
            Assert.Equal(withCoordinates.Id, result.Id);
            Assert.Equal(50.4501, result.Coordinates!.Value.Latitude, precision: 10);
            Assert.Equal(30.5234, result.Coordinates!.Value.Longitude, precision: 10);
        }
    }
}
