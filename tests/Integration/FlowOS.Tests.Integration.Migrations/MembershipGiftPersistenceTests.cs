// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// D52-X39 (#11551) — what only a real server proves: the gift and its purchase round-trip, one code opens one gift across every space, and two settlements of one gift purchase leave one gift (the purchase's xmin).
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class MembershipGiftPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"flowos_membership_gift_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<MembershipsDbContext> Options() =>
        new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<MembershipPurchase> SeedGiftPurchaseAsync(PlatformActorId buyer)
    {
        var plan = MembershipPlan.Create(TenantId.New(), "8 visits", 8, false, 60, 160_000, giftValidMonths: 6);
        var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), buyer, "Марія", "Вітаю", Now);
        await using var ctx = new MembershipsDbContext(Options());
        ctx.AddRange(plan, purchase);
        await ctx.SaveChangesAsync();
        return purchase;
    }

    private async Task<ProbeAnswer> ProbeAsync(PlatformActorId actor)
    {
        await using var ctx = new MembershipsDbContext(Options());
        return await new MembershipGiftsEmptinessProbe(ctx).ProbeAsync(actor, CancellationToken.None);
    }

    [Fact]
    public async Task TheGiftAndItsPurchase_RoundTrip_AndTheProbeFindsTheBuyer()
    {
        var buyer = PlatformActorId.New();
        var nobody = await ProbeAsync(buyer);
        var seeded = await SeedGiftPurchaseAsync(buyer);
        var unpaid = await ProbeAsync(buyer);
        var code = GiftCode.New();

        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var purchase = await ctx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
            Assert.True(purchase.IsGift);
            await new MembershipGiftRepository(ctx).AddAsync(purchase.IssueGift(code, Now, Now, buyer), CancellationToken.None);
            await ctx.SaveChangesAsync();
        }

        await using var check = new MembershipsDbContext(Options());
        var gift = await check.MembershipGifts.AsNoTracking().SingleAsync(g => g.Code == code);
        var stored = await check.MembershipPurchases.AsNoTracking().SingleAsync(p => p.Id == seeded.Id);
        Assert.Equal(gift.Id, stored.GiftId);
        Assert.Equal("Вітаю", stored.GiftWish);
        Assert.Equal(GiftState.Issued, gift.State);
        Assert.Equal(buyer, gift.Buyer);
        Assert.Equal(buyer, gift.ConfirmedBy);
        Assert.Equal(Now.AddMonths(6), gift.ValidUntil);
        Assert.Null(gift.ActivatedBy);
        Assert.Null(gift.ActivatedMembershipId);
        Assert.Equal(ProbeAnswer.Zero, nobody);
        Assert.Equal(ProbeAnswer.NonZero, unpaid);
        Assert.Equal(ProbeAnswer.NonZero, await ProbeAsync(buyer));
        Assert.Equal(ProbeAnswer.Zero, await ProbeAsync(PlatformActorId.New()));
    }

    [Fact]
    public async Task OneCode_OpensOneGift_AcrossSpaces()
    {
        var first = await SeedGiftPurchaseAsync(PlatformActorId.New());
        var second = await SeedGiftPurchaseAsync(PlatformActorId.New());
        var code = GiftCode.New();

        await using var ctx = new MembershipsDbContext(Options());
        var one = await ctx.MembershipPurchases.SingleAsync(p => p.Id == first.Id);
        ctx.Add(one.IssueGift(code, Now, Now));
        await ctx.SaveChangesAsync();
        var two = await ctx.MembershipPurchases.SingleAsync(p => p.Id == second.Id);
        ctx.Add(two.IssueGift(code, Now, Now));

        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());

        Assert.Contains("ux_membership_gifts_code", refused.InnerException!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoSettlementsOfOneGiftPurchase_LeaveOneGift()
    {
        var seeded = await SeedGiftPurchaseAsync(PlatformActorId.New());
        await using var firstCtx = new MembershipsDbContext(Options());
        await using var secondCtx = new MembershipsDbContext(Options());
        var first = await firstCtx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
        var second = await secondCtx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
        var winner = first.IssueGift(GiftCode.New(), Now, Now);
        firstCtx.Add(winner);
        secondCtx.Add(second.IssueGift(GiftCode.New(), Now, Now));

        await new MembershipPurchaseRepository(firstCtx).SaveChangesAsync(CancellationToken.None);
        await Assert.ThrowsAnyAsync<Exception>(() => new MembershipPurchaseRepository(secondCtx).SaveChangesAsync(CancellationToken.None));

        await using var check = new MembershipsDbContext(Options());
        Assert.Equal(winner.Id, (await check.MembershipGifts.AsNoTracking().SingleAsync(g => g.PurchaseId == seeded.Id.Value)).Id);
    }
}
