// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #6957 / DEC-165 — the studio's default class format and room link: NULL on a freshly migrated row, and a
// set value round-trips through the string mapping.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class TenantDefaultClassPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string Room = "https://meet.example.com/studio-room";

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_tenant_default_class_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<Tenant> PersistAndReloadAsync(string slug, Action<Tenant>? configure = null)
    {
        await using (var ctx = new PlatformDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var id = new TenantId(Guid.NewGuid());
        var tenant = Tenant.Create(id, "Studio " + slug, slug);
        configure?.Invoke(tenant);

        await using (var ctx = new PlatformDbContext(Options()))
        {
            ctx.Tenants.Add(tenant);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PlatformDbContext(Options());
        return await read.Tenants.AsNoTracking().FirstAsync(t => t.Id == id);
    }

    [Fact]
    public async Task NewTenant_PersistsWithNoDefaults()
    {
        var reloaded = await PersistAndReloadAsync("no-defaults");

        Assert.Null(reloaded.DefaultClassFormat);
        Assert.Null(reloaded.DefaultMeetingLink);
    }

    [Fact]
    public async Task Defaults_RoundTrip()
    {
        var reloaded = await PersistAndReloadAsync("with-defaults", t =>
        {
            t.SetDefaultClassFormat(ClassFormat.Online);
            t.SetDefaultMeetingLink(Room);
        });

        Assert.Equal(ClassFormat.Online, reloaded.DefaultClassFormat);
        Assert.Equal(Room, reloaded.DefaultMeetingLink);
    }

    [Fact]
    public async Task InPersonDefault_IsDistinctFromNone()
    {
        var reloaded = await PersistAndReloadAsync("in-person", t => t.SetDefaultClassFormat(ClassFormat.InPerson));

        Assert.Equal(ClassFormat.InPerson, reloaded.DefaultClassFormat);
    }
}
