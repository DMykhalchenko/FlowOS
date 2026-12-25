// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #10946: BackfillSourcePlanId gives every membership that was BOUGHT as a kind the kind it came from, through its completed purchase — so «N активних» of the kinds list is not empty on a studio that has sold
// memberships for months. A membership issued by hand has no purchase and stays without a kind (a name match would be a guess); one that already has a kind is not touched.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class BackfillSourcePlanIdTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    // The migration immediately before the backfill — it adds source_plan_id, so the column exists and can be left empty before the backfill runs.
    private const string BeforeBackfill = "20261119205334_AddSourcePlanId";

    private static readonly DateTimeOffset Now = new(2026, 11, 19, 0, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_backfill_plan_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task Backfill_GivesABoughtMembershipItsKind_AndLeavesTheHandIssuedAndTheAlreadyLabelledAlone()
    {
        var plan = MembershipPlan.Create(_tenant, "8 visits", 8, false, 60, 160_000);
        var other = Guid.NewGuid();
        var client = MembershipClientId.New();

        var bought = Membership.Create(_tenant, client, "8 visits", 8, Now, Now.AddDays(60));
        var byHand = Membership.Create(_tenant, client, "Own", 5, Now, Now.AddDays(30));
        var alreadyLabelled = Membership.Create(_tenant, client, "8 visits", 8, Now, Now.AddDays(60), sourcePlanId: other);
        var purchase = MembershipPurchase.Request(plan, client, Now);
        purchase.Complete(bought.Id, Now);
        var purchaseOfLabelled = MembershipPurchase.Request(plan, client, Now);
        purchaseOfLabelled.Complete(alreadyLabelled.Id, Now);

        // Seeded on the newest schema, then rolled back: the current model carries columns the older schema does not, so it cannot write there (#11576, #11551). Nothing references a plan row, so none is stored.
        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            ctx.AddRange(bought, byHand, alreadyLabelled, purchase, purchaseOfLabelled);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.GetService<IMigrator>().MigrateAsync(BeforeBackfill);

        await using (var ctx = new MembershipsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        await using var verify = new MembershipsDbContext(Options());
        var rows = await verify.Memberships.AsNoTracking().ToDictionaryAsync(m => m.Id);

        Assert.Equal(plan.Id.Value, rows[bought.Id].SourcePlanId);
        Assert.Null(rows[byHand.Id].SourcePlanId);
        Assert.Equal(other, rows[alreadyLabelled.Id].SourcePlanId);
    }
}
