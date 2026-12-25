// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// D52-X44 (#11629) — `GetByClientsAcrossTenantsAsync` is the student's read of their own memberships in every space. Until now only doubles stood in for it; the query itself, against a real database,
// is what answers «all of mine and nobody else's».
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MembershipsAcrossSpacesPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset From = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Until = new(2099, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_memberships_across_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() => new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheMembershipsOfTheGivenClients_AreReturned_InEverySpace_AndNobodyElses()
    {
        var yoga = TenantId.New();
        var dance = TenantId.New();
        var mineInYoga = MembershipClientId.New();
        var mineInDance = MembershipClientId.New();
        var someoneElse = MembershipClientId.New();

        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            ctx.Memberships.AddRange(
                Membership.Create(yoga, mineInYoga, "Yoga 8", 8, From, Until),
                Membership.Create(dance, mineInDance, "Dance 4", 4, From, Until),
                Membership.Create(yoga, someoneElse, "Not mine", 8, From, Until));
            await ctx.SaveChangesAsync();
        }

        await using var verify = new MembershipsDbContext(Options());
        var repository = new MembershipRepository(verify);

        var mine = await repository.GetByClientsAcrossTenantsAsync([mineInYoga, mineInDance], CancellationToken.None);

        Assert.Equal(["Dance 4", "Yoga 8"], mine.Select(m => m.PlanName).Order());
        Assert.Equal(new[] { dance.Value, yoga.Value }.Order(), mine.Select(m => m.TenantId.Value).Order());
        Assert.Empty(await repository.GetByClientsAcrossTenantsAsync([], CancellationToken.None));
    }
}
