// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #5621 — the studio's booking-cancellation window, replacing the hardcoded 24h literal every
// booking-cancellation call site used to repeat. Domain unit tests (TenantTests) cover the aggregate's
// own boundary (negative refused, zero accepted); this covers the two things only a real database can:
// a NEWLY MIGRATED column defaults an existing row to 4h rather than 0 or NULL, and a non-default value
// actually round-trips through the mapping (`GetCancellationWindowHoursAsync`'s read path).
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TenantCancellationWindowPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_tenant_cancellation_window_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static Tenant NewTenant(TenantId id, string slug) => Tenant.Create(id, "Studio " + slug, slug);

    // A row inserted through the normal write path never sets the column explicitly (Tenant.Create
    // leaves CancellationWindowHours at its property default), so this is the mapping's own DEFAULT
    // VALUE taking effect at the database, not the aggregate's in-memory default masking a schema gap.
    [Fact]
    public async Task NewTenant_PersistsWithTheDefaultWindow()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.Add(NewTenant(id, "default-window"));
            await ctx.SaveChangesAsync();
        }

        await using (var read = new PlatformDbContext(Options()))
        {
            var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

            Assert.Equal(Tenant.DefaultCancellationWindowHours, reloaded.CancellationWindowHours);
        }
    }

    // The direction that matters for #5621's whole point: a studio that changed the setting away from
    // the default gets that non-default value back, not silently rounded to the default it started at.
    [Fact]
    public async Task NonDefaultWindow_RoundTrips()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var tenant = NewTenant(id, "twelve-hour-window");
            tenant.SetCancellationWindowHours(12);
            ctx.Tenants.Add(tenant);
            await ctx.SaveChangesAsync();
        }

        await using (var read = new PlatformDbContext(Options()))
        {
            var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

            Assert.Equal(12, reloaded.CancellationWindowHours);
        }
    }

    // Zero is a legitimate policy (cancellable right up to class start) — distinct from the default and
    // from a column that silently coalesced an unset value to something else.
    [Fact]
    public async Task ZeroWindow_RoundTrips()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var tenant = NewTenant(id, "zero-window");
            tenant.SetCancellationWindowHours(0);
            ctx.Tenants.Add(tenant);
            await ctx.SaveChangesAsync();
        }

        await using (var read = new PlatformDbContext(Options()))
        {
            var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

            Assert.Equal(0, reloaded.CancellationWindowHours);
        }
    }

    // D52-X90 / #7677 — the space's low-attendance reminder hours: a NEWLY MIGRATED row gets six, and a chosen value comes back as chosen.
    [Fact]
    public async Task LowAttendanceWarningHours_DefaultsToSix_AndARoundTripKeepsTheChoice()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var plain = new TenantId(Guid.NewGuid());
        var chosen = new TenantId(Guid.NewGuid());
        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.Add(NewTenant(plain, "warning-default"));
            var tenant = NewTenant(chosen, "warning-twelve");
            tenant.SetLowAttendanceWarningHours(12);
            ctx.Tenants.Add(tenant);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PlatformDbContext(Options());
        Assert.Equal(6, (await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == plain)).LowAttendanceWarningHours);
        Assert.Equal(12, (await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == chosen)).LowAttendanceWarningHours);
    }
}
