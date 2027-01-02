// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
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

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_membership_gift_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new MembershipsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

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

    // #14120 — their own purchase and the gift they began are read apart; only a server proves the filter on the buyer translates.
    [Fact]
    public async Task TheLatestOwnPurchase_AndTheLatestGift_AreReadApart()
    {
        var plan = MembershipPlan.Create(TenantId.New(), "8 visits", 8, false, 60, 160_000, giftValidMonths: 6);
        var client = MembershipClientId.New();
        var own = MembershipPurchase.Request(plan, client, Now.AddDays(-2));
        var gift = MembershipPurchase.RequestGift(plan, client, PlatformActorId.New(), "Марія", null, Now);
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            ctx.AddRange(plan, own, gift);
            await ctx.SaveChangesAsync();
        }

        await using var check = new MembershipsDbContext(Options());
        var purchases = new MembershipPurchaseRepository(check);
        Assert.Equal(own.Id, (await purchases.FindLatestForPlanAsync(plan.TenantId, client, plan.Id, gift: false, CancellationToken.None))!.Id);
        Assert.Equal(gift.Id, (await purchases.FindLatestForPlanAsync(plan.TenantId, client, plan.Id, gift: true, CancellationToken.None))!.Id);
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
            await new MembershipGiftRepository(ctx).AddAsync(purchase.IssueGift(code, Now, TimeZoneInfo.Utc, Now, buyer), CancellationToken.None);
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
        Assert.Equal(new DateTimeOffset(Now.UtcDateTime.Date.AddMonths(6).AddDays(1).AddSeconds(-1), TimeSpan.Zero), gift.ValidUntil);
        Assert.Null(gift.ActivatedBy);
        Assert.Null(gift.ActivatedMembershipId);
        Assert.Equal(ProbeAnswer.Zero, nobody);
        Assert.Equal(ProbeAnswer.NonZero, unpaid);
        Assert.Equal(ProbeAnswer.NonZero, await ProbeAsync(buyer));
        Assert.Equal(ProbeAnswer.Zero, await ProbeAsync(PlatformActorId.New()));
    }

    // The buyer's notice reads the gift its event names, within the event's space only.
    [Fact]
    public async Task AGift_IsFoundById_InItsOwnSpaceOnly()
    {
        var code = await SeedIssuedGiftAsync();
        await using var ctx = new MembershipsDbContext(Options());
        var stored = await ctx.MembershipGifts.AsNoTracking().SingleAsync(g => g.Code == code);
        var repository = new MembershipGiftRepository(ctx);

        Assert.Equal(stored.Id, (await repository.FindAsync(stored.TenantId, stored.Id, CancellationToken.None))?.Id);
        Assert.Null(await repository.FindAsync(TenantId.New(), stored.Id, CancellationToken.None));
        Assert.Null(await repository.FindAsync(stored.TenantId, MembershipGiftId.New(), CancellationToken.None));
    }

    // The seller's list: this space's gifts still open, the one that ends soonest first; a spent one, one past its date and another space's are not in it. Their purchases are read within the space only.
    [Fact]
    public async Task TheSellersList_HoldsOnlyThisSpacesOpenGifts_AndTheirPurchases()
    {
        var space = TenantId.New();
        async Task<(MembershipPurchase Purchase, MembershipGift Gift)> SellAsync(TenantId tenant, int months)
        {
            var plan = MembershipPlan.Create(tenant, "8 visits", 8, false, 60, 160_000, giftValidMonths: months);
            var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), PlatformActorId.New(), "Марія", null, Now);
            var gift = purchase.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
            await using var ctx = new MembershipsDbContext(Options());
            ctx.AddRange(plan, purchase, gift);
            await ctx.SaveChangesAsync();
            return (purchase, gift);
        }

        var later = await SellAsync(space, 12);
        var sooner = await SellAsync(space, 6);
        var lapsed = await SellAsync(space, 1);
        var spent = await SellAsync(space, 6);
        var other = await SellAsync(TenantId.New(), 6);
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            (await ctx.MembershipGifts.SingleAsync(g => g.Id == spent.Gift.Id)).Activate(PlatformActorId.New(), MembershipId.New(), Now.AddDays(1));
            await ctx.SaveChangesAsync();
        }

        await using var read = new MembershipsDbContext(Options());
        var open = await new MembershipGiftRepository(read).GetUnactivatedAsync(space, Now.AddMonths(2), CancellationToken.None);
        var purchases = await new MembershipPurchaseRepository(read).GetByIdsAsync(space, [sooner.Purchase.Id, later.Purchase.Id, other.Purchase.Id], CancellationToken.None);

        Assert.Equal([sooner.Gift.Id, later.Gift.Id], open.Select(g => g.Id));
        Assert.DoesNotContain(open, g => g.Id == lapsed.Gift.Id);
        Assert.Equal(new[] { sooner.Purchase.Id.Value, later.Purchase.Id.Value }.Order(), purchases.Select(p => p.Id.Value).Order());
    }

    // The seller's returned list: this space's gifts whose money went back at the given moment or later, the one returned last first; an open one, one returned earlier and another space's are not in it.
    [Fact]
    public async Task TheReturnedList_HoldsOnlyThisSpacesGiftsReturnedSince_TheLastFirst()
    {
        var space = TenantId.New();
        async Task<MembershipGift> SellAsync(TenantId tenant, DateTimeOffset? returnedAt)
        {
            var plan = MembershipPlan.Create(tenant, "8 visits", 8, false, 60, 160_000, giftValidMonths: 6);
            var purchase = MembershipPurchase.RequestGift(plan, MembershipClientId.New(), PlatformActorId.New(), "Марія", null, Now);
            var gift = purchase.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
            if (returnedAt is { } when)
                gift.Refund(when);
            await using var ctx = new MembershipsDbContext(Options());
            ctx.AddRange(plan, purchase, gift);
            await ctx.SaveChangesAsync();
            return gift;
        }

        var since = Now.AddDays(10);
        var onTheEdge = await SellAsync(space, since);
        var last = await SellAsync(space, since.AddDays(5));
        var tooOld = await SellAsync(space, since.AddSeconds(-1));
        var open = await SellAsync(space, null);
        await SellAsync(TenantId.New(), since.AddDays(1));

        await using var read = new MembershipsDbContext(Options());
        var returned = await new MembershipGiftRepository(read).GetReturnedSinceAsync(space, since, CancellationToken.None);

        Assert.Equal([last.Id, onTheEdge.Id], returned.Select(g => g.Id));
        Assert.DoesNotContain(returned, g => g.Id == tooOld.Id || g.Id == open.Id);
    }

    [Fact]
    public async Task OneCode_OpensOneGift_AcrossSpaces()
    {
        var first = await SeedGiftPurchaseAsync(PlatformActorId.New());
        var second = await SeedGiftPurchaseAsync(PlatformActorId.New());
        var code = GiftCode.New();

        await using var ctx = new MembershipsDbContext(Options());
        var one = await ctx.MembershipPurchases.SingleAsync(p => p.Id == first.Id);
        ctx.Add(one.IssueGift(code, Now, TimeZoneInfo.Utc, Now));
        await ctx.SaveChangesAsync();
        var two = await ctx.MembershipPurchases.SingleAsync(p => p.Id == second.Id);
        ctx.Add(two.IssueGift(code, Now, TimeZoneInfo.Utc, Now));

        var refused = await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());

        Assert.Contains("ux_membership_gifts_code", refused.InnerException!.Message, StringComparison.Ordinal);
    }

    // D52-X39c — «Мої оплати» asks across spaces for the gifts among a person's purchases: the buyer's own come back with their gifts, another buyer's id adds nothing.
    [Fact]
    public async Task TheBuyersGifts_AreFoundAcrossSpaces_AndNobodyElses()
    {
        var buyer = PlatformActorId.New();
        var here = await SeedGiftPurchaseAsync(buyer);
        var there = await SeedGiftPurchaseAsync(buyer);
        var strangers = await SeedGiftPurchaseAsync(PlatformActorId.New());
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var purchase = await ctx.MembershipPurchases.SingleAsync(p => p.Id == there.Id);
            ctx.Add(purchase.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now));
            await ctx.SaveChangesAsync();
        }

        await using var read = new MembershipsDbContext(Options());
        var purchases = await new MembershipPurchaseRepository(read).GetGiftsOfBuyerAsync(buyer, [here.Id, there.Id, strangers.Id], CancellationToken.None);
        var gifts = await new MembershipGiftRepository(read).GetByPurchasesAsync([here.Id.Value, there.Id.Value], CancellationToken.None);

        Assert.Equal(new[] { here.Id.Value, there.Id.Value }.Order(), purchases.Select(p => p.Id.Value).Order());
        Assert.Equal(there.Id.Value, Assert.Single(gifts).PurchaseId);
    }

    // Two presses of «Активувати» at once, each in its own scope: the gift's row version lets one through, the other retries, reads the winner and is answered by it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoActivationsAtOnce_MakeOneMembership(bool samePerson)
    {
        var seeded = await SeedGiftPurchaseAsync(PlatformActorId.New());
        var code = GiftCode.New();
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var purchase = await ctx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
            ctx.Add(purchase.IssueGift(code, Now, TimeZoneInfo.Utc, Now));
            await ctx.SaveChangesAsync();
        }

        var firstPerson = PlatformActorId.New();
        var secondPerson = samePerson ? firstPerson : PlatformActorId.New();
        using var bothRead = new Barrier(2);

        async Task<string> PressAsync(PlatformActorId who)
        {
            await using var ctx = new MembershipsDbContext(Options());
            var handler = new ActivateMembershipGiftHandler(
                new HeldGiftRepository(new MembershipGiftRepository(ctx), bothRead), new MembershipPurchaseRepository(ctx), new MembershipRepository(ctx), TimeProvider.System);
            try
            {
                var made = await handler.HandleAsync(
                    new ActivateMembershipGiftCommand(code.Value, seeded.TenantId, who, MembershipClientId.New(), new DateOnly(2026, 12, 1)), CancellationToken.None);
                return made.Value.ToString();
            }
            catch (InvalidOperationException refused)
            {
                return refused.Message;
            }
        }

        var answers = await Task.WhenAll(Task.Run(() => PressAsync(firstPerson)), Task.Run(() => PressAsync(secondPerson)));

        await using var check = new MembershipsDbContext(Options());
        var membership = Assert.Single(await check.Memberships.AsNoTracking().Where(m => m.TenantId == seeded.TenantId).ToListAsync());
        if (samePerson)
            Assert.All(answers, a => Assert.Equal(membership.Id.Value.ToString(), a));
        else
            Assert.Equal(new[] { "gift.already_activated", membership.Id.Value.ToString() }.Order(StringComparer.Ordinal), answers.Order(StringComparer.Ordinal));
        Assert.Equal(membership.Id, (await check.MembershipGifts.AsNoTracking().SingleAsync(g => g.Code == code)).ActivatedMembershipId);
    }

    // Holds each press after its FIRST read until the other has read too, so both start from an unactivated gift and the race is certain, not lucky.
    private sealed class HeldGiftRepository(IMembershipGiftRepository inner, Barrier bothRead) : IMembershipGiftRepository
    {
        private bool _held;

        public Task AddAsync(MembershipGift gift, CancellationToken cancellationToken) => inner.AddAsync(gift, cancellationToken);

        public Task<MembershipGift?> FindAsync(TenantId tenantId, MembershipGiftId giftId, CancellationToken cancellationToken) => inner.FindAsync(tenantId, giftId, cancellationToken);

        public Task<IReadOnlyList<MembershipGift>> GetUnactivatedAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken) => inner.GetUnactivatedAsync(tenantId, now, cancellationToken);

        public Task<IReadOnlyList<MembershipGift>> GetReturnedSinceAsync(TenantId tenantId, DateTimeOffset since, CancellationToken cancellationToken) => inner.GetReturnedSinceAsync(tenantId, since, cancellationToken);

        public Task<IReadOnlyList<MembershipGift>> GetIssuedPastDateAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) => inner.GetIssuedPastDateAsync(now, batchSize, cancellationToken);

        public Task<bool> TrySaveConcurrentlyAsync(MembershipGift gift, CancellationToken cancellationToken) => inner.TrySaveConcurrentlyAsync(gift, cancellationToken);

        public Task<MembershipGift?> FindByPurchaseAsync(TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken) => inner.FindByPurchaseAsync(tenantId, purchaseId, cancellationToken);

        public Task<IReadOnlyList<MembershipGift>> GetInvolvingActorAsync(PlatformActorId actor, CancellationToken cancellationToken) => inner.GetInvolvingActorAsync(actor, cancellationToken);

        public Task<IReadOnlyList<MembershipGift>> GetByPurchasesAsync(IReadOnlyCollection<Guid> purchaseIds, CancellationToken cancellationToken) => inner.GetByPurchasesAsync(purchaseIds, cancellationToken);

        public async Task<MembershipGift?> FindByCodeAsync(GiftCode code, CancellationToken cancellationToken)
        {
            var gift = await inner.FindByCodeAsync(code, cancellationToken);
            if (!_held)
            {
                _held = true;
                Assert.True(bothRead.SignalAndWait(TimeSpan.FromSeconds(20), cancellationToken));
            }

            return gift;
        }
    }

    private async Task<GiftCode> SeedIssuedGiftAsync()
    {
        var seeded = await SeedGiftPurchaseAsync(PlatformActorId.New());
        var code = GiftCode.New();
        await using var ctx = new MembershipsDbContext(Options());
        var purchase = await ctx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
        ctx.Add(purchase.IssueGift(code, Now, TimeZoneInfo.Utc, Now));
        await ctx.SaveChangesAsync();
        return code;
    }

    // The sweep's read crosses spaces and takes only what is still Issued and past its date; a gift activated while the sweep holds it is left activated, and the next row is still saved.
    [Fact]
    public async Task TheSweep_TakesOnlyOverdueIssuedGifts_AndLosingARaceLeavesTheOthersSaved()
    {
        var raced = await SeedIssuedGiftAsync();
        var plain = await SeedIssuedGiftAsync();
        var spent = await SeedIssuedGiftAsync();
        await using (var ctx = new MembershipsDbContext(Options()))
        {
            var gift = await ctx.MembershipGifts.SingleAsync(g => g.Code == spent);
            gift.Activate(PlatformActorId.New(), MembershipId.New(), Now.AddDays(1));
            await ctx.SaveChangesAsync();
        }

        var after = Now.AddMonths(6).AddDays(1);
        await using var sweep = new MembershipsDbContext(Options());
        var repository = new MembershipGiftRepository(sweep);
        Assert.Empty(await repository.GetIssuedPastDateAsync(Now.AddMonths(6), 10, CancellationToken.None));
        var due = await repository.GetIssuedPastDateAsync(after, 10, CancellationToken.None);
        Assert.Equal(new[] { raced.Value, plain.Value }.Order(StringComparer.Ordinal), due.Select(g => g.Code.Value).Order(StringComparer.Ordinal));

        await using (var other = new MembershipsDbContext(Options()))
        {
            var gift = await other.MembershipGifts.SingleAsync(g => g.Code == raced);
            gift.Activate(PlatformActorId.New(), MembershipId.New(), Now.AddMonths(5));
            await other.SaveChangesAsync();
        }

        var results = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var gift in due.OrderBy(g => g.Code == raced ? 0 : 1))
        {
            gift.Expire(after);
            results[gift.Code.Value] = await repository.TrySaveConcurrentlyAsync(gift, CancellationToken.None);
        }

        Assert.False(results[raced.Value]);
        Assert.True(results[plain.Value]);
        await using var check = new MembershipsDbContext(Options());
        Assert.Equal(GiftState.Activated, (await check.MembershipGifts.AsNoTracking().SingleAsync(g => g.Code == raced)).State);
        Assert.Equal(GiftState.Expired, (await check.MembershipGifts.AsNoTracking().SingleAsync(g => g.Code == plain)).State);
    }

    [Fact]
    public async Task TwoSettlementsOfOneGiftPurchase_LeaveOneGift()
    {
        var seeded = await SeedGiftPurchaseAsync(PlatformActorId.New());
        await using var firstCtx = new MembershipsDbContext(Options());
        await using var secondCtx = new MembershipsDbContext(Options());
        var first = await firstCtx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
        var second = await secondCtx.MembershipPurchases.SingleAsync(p => p.Id == seeded.Id);
        var winner = first.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now);
        firstCtx.Add(winner);
        secondCtx.Add(second.IssueGift(GiftCode.New(), Now, TimeZoneInfo.Utc, Now));

        await new MembershipPurchaseRepository(firstCtx).SaveChangesAsync(CancellationToken.None);
        await Assert.ThrowsAnyAsync<Exception>(() => new MembershipPurchaseRepository(secondCtx).SaveChangesAsync(CancellationToken.None));

        await using var check = new MembershipsDbContext(Options());
        Assert.Equal(winner.Id, (await check.MembershipGifts.AsNoTracking().SingleAsync(g => g.PurchaseId == seeded.Id.Value)).Id);
    }
}
