// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #13305 — an enum column with a database default and no configured sentinel logs BoolWithDefaultWarning at every start: EF cannot tell
// "never set" from "set to the CLR default (0)" and would write the database default for a 0. Neither enum can be 0 in a stored row
// (PlanScopes.Ensure refuses a scope that applies to nothing, SessionFormat starts at 1), so the sentinel is stated as that 0, not as
// a new rule. The model test needs no server; the round trip proves the value that matters is written and read back unchanged.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class DatabaseDefaultSentinelTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_default_sentinel_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(MembershipsOptions());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> MembershipsOptions() =>
        new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public void TheModelsOfMembershipsAndRelationships_RaiseNoBoolWithDefaultWarning()
    {
        var warnings = new List<string>();

        var memberships = new MembershipsDbContext(new DbContextOptionsBuilder<MembershipsDbContext>()
            .UseNpgsql("Host=unused;Database=unused")
            .LogTo(warnings.Add, [RelationalEventId.BoolWithDefaultWarning]).Options);
        var relationships = new RelationshipsDbContext(new DbContextOptionsBuilder<RelationshipsDbContext>()
            .UseNpgsql("Host=unused;Database=unused")
            .LogTo(warnings.Add, [RelationalEventId.BoolWithDefaultWarning]).Options);

        Assert.NotNull(memberships.Model);
        Assert.NotNull(relationships.Model);
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData(PlanScope.Group)]
    [InlineData(PlanScope.Online)]
    [InlineData(PlanScope.Group | PlanScope.Individual)]
    [InlineData(PlanScopes.Applied)]
    [InlineData(PlanScopes.All)]
    public async Task APlanScope_IsWrittenAndReadBackUnchanged(PlanScope scope)
    {
        var plan = MembershipPlan.Create(TenantId.New(), "8 visits", 8, false, 60, 160_000, scope: scope);
        await using (var write = new MembershipsDbContext(MembershipsOptions()))
        {
            write.Add(plan);
            await write.SaveChangesAsync();
        }

        await using var read = new MembershipsDbContext(MembershipsOptions());
        Assert.Equal(scope, (await read.Set<MembershipPlan>().SingleAsync(p => p.Id == plan.Id)).Scope);
    }

    [Fact]
    public void ASessionFormat_StartsAboveZero_SoTheZeroSentinelNeverHidesAValue()
    {
        Assert.All(Enum.GetValues<SessionFormat>(), format => Assert.NotEqual(0, (int)format));
    }
}
