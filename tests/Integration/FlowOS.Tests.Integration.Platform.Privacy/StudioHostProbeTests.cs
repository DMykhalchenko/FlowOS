// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Platform.Privacy;

/// <summary>#6776 — who may dismiss a recommendation addressed to a studio: a Host whose home tenant is that studio.</summary>
[Trait("Category", "RequiresContainer")]
[Collection(PlatformPrivacyPostgresCollection.Name)]
public sealed class StudioHostProbeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"studio_host_probe_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PlatformDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PlatformDbContext> Options() =>
        new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql(_connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .Options;

    private PlatformDbContext Db() => new(Options());

    private async Task<PlatformActorId> SeedAsync(TenantId studio, string phone, params string[] roles)
    {
        await using var db = Db();
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create(phone), studio, $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        db.Users.Add(user);
        foreach (var name in roles)
        {
            var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == name);
            if (role is null)
            {
                role = new FlowOSRole(name) { NormalizedName = name.ToUpperInvariant() };
                db.Roles.Add(role);
                await db.SaveChangesAsync();
            }

            db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        }

        await db.SaveChangesAsync();
        return new PlatformActorId(user.Id);
    }

    [Fact]
    public async Task AHostOfTheStudio_IsAHost()
    {
        var studio = TenantId.New();
        var host = await SeedAsync(studio, "+380671110001", FlowOSRoles.Host);

        await using var db = Db();
        Assert.True(await new StudioHostProbe(db).IsHostAsync(host, studio, default));
    }

    [Fact]
    public async Task AHostOfAnotherStudio_IsNotAHostOfThisOne()
    {
        var host = await SeedAsync(TenantId.New(), "+380671110002", FlowOSRoles.Host);

        await using var db = Db();
        Assert.False(await new StudioHostProbe(db).IsHostAsync(host, TenantId.New(), default));
    }

    [Fact]
    public async Task AccountOfTheStudioWithoutTheHostRole_IsNotAHost()
    {
        var studio = TenantId.New();
        var teacher = await SeedAsync(studio, "+380671110003", FlowOSRoles.Teacher);

        await using var db = Db();
        Assert.False(await new StudioHostProbe(db).IsHostAsync(teacher, studio, default));
    }

    [Fact]
    public async Task AnUnknownActor_IsNotAHost()
    {
        await using var db = Db();
        Assert.False(await new StudioHostProbe(db).IsHostAsync(PlatformActorId.New(), TenantId.New(), default));
    }
}
