// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// ADR-0029 / #10937 L3 — two settlement events of ONE purchase (cash accepted, and the online payment settling) land in different outbox batches and are handled at the same time. Both read the purchase as
// `Requested`, both grant a membership, both complete it. The status guard in MembershipGrantOnSettlementHandler is a plain read and cannot see the other writer; before the row version on the purchase both
// saves went through and the payer held two memberships for one payment. Runs against a real server on purpose: the check is Postgres's xmin, which no in-memory provider has.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MembershipPurchaseConcurrentGrantTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_purchase_concurrent_grant_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TwoGrantsOfOnePurchase_TheSecondSaveIsRefused_AndOnlyOneMembershipExists()
    {
        var tenant = TenantId.New();
        var client = MembershipClientId.New();
        var plan = MembershipPlan.Create(tenant, "8 visits", 8, false, 60, 160_000);
        var purchase = MembershipPurchase.Request(plan, client, Now);
        await using (var seed = new MembershipsDbContext(Options()))
        {
            seed.Add(plan);
            seed.Add(purchase);
            await seed.SaveChangesAsync();
        }

        await using var firstCtx = new MembershipsDbContext(Options());
        await using var secondCtx = new MembershipsDbContext(Options());
        var first = new MembershipRepository(firstCtx);
        var second = new MembershipRepository(secondCtx);
        var firstPurchase = await firstCtx.Set<MembershipPurchase>().SingleAsync(p => p.Id == purchase.Id);
        var secondPurchase = await secondCtx.Set<MembershipPurchase>().SingleAsync(p => p.Id == purchase.Id);
        Assert.Equal(MembershipPurchaseStatus.Requested, firstPurchase.Status);
        Assert.Equal(MembershipPurchaseStatus.Requested, secondPurchase.Status);

        var firstMembership = Membership.Create(tenant, client, "8 visits", 8, Now, Now.AddDays(60));
        await first.AddAsync(firstMembership, CancellationToken.None);
        firstPurchase.Complete(firstMembership.Id, Now);
        var secondMembership = Membership.Create(tenant, client, "8 visits", 8, Now, Now.AddDays(60));
        await second.AddAsync(secondMembership, CancellationToken.None);
        secondPurchase.Complete(secondMembership.Id, Now);

        await first.SaveChangesAsync(CancellationToken.None);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => second.SaveChangesAsync(CancellationToken.None));

        Assert.Equal(MembershipConflict.Code, refused.Message);
        await using var check = new MembershipsDbContext(Options());
        var memberships = await check.Memberships.AsNoTracking().Where(m => m.TenantId == tenant).ToListAsync();
        Assert.Equal(firstMembership.Id, Assert.Single(memberships).Id);
        var stored = await check.Set<MembershipPurchase>().AsNoTracking().SingleAsync(p => p.Id == purchase.Id);
        Assert.Equal(firstMembership.Id, stored.MembershipId);
    }
}
