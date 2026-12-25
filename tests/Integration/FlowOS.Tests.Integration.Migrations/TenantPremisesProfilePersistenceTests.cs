// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// DEC-229 item 1 — the kind and the operating mode of a space. The domain tests cover the aggregate; this covers
// what only a database can: a tenant that existed BEFORE the columns reads as a studio in rental mode, and a
// non-zero value round-trips instead of being dropped from the INSERT as the CLR default.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TenantPremisesProfilePersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_tenant_premises_profile_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ARowThatPredatesTheMigration_ReadsAsAStudioInRentalMode()
    {
        const string previousMigration = "20261016155345_AddOutboxNotifyTrigger";
        var id = Guid.NewGuid();

        await using (var ctx = new PlatformDbContext(Options()))
        {
            await ctx.GetService<IMigrator>().MigrateAsync(previousMigration);
            await ctx.Database.ExecuteSqlAsync(
                $"""INSERT INTO platform.tenants (id, name, slug, status) VALUES ({id}, 'Legacy', {"legacy-" + id.ToString("N")}, 0)""");
        }

        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var read = new PlatformDbContext(Options());
        var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == new TenantId(id));

        Assert.Equal(PremisesKind.Studio, reloaded.PremisesKind);
        Assert.Equal(OperatingMode.Rental, reloaded.OperatingMode);
    }

    [Fact]
    public async Task ANonDefaultProfile_RoundTrips()
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());

        await using (var ctx = new PlatformDbContext(Options()))
        {
            var tenant = Tenant.Create(id, "Studio B", "studio-b");
            tenant.SetPremisesProfile(PremisesKind.Coworking, OperatingMode.Both);
            ctx.Tenants.Add(tenant);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PlatformDbContext(Options());
        var reloaded = await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);

        Assert.Equal(PremisesKind.Coworking, reloaded.PremisesKind);
        Assert.Equal(OperatingMode.Both, reloaded.OperatingMode);
    }
}
