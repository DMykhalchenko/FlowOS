// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// D52-X39b (#11551) — the code opens a gift for whoever holds it, so the read answers its buyer only, for the plan the page is about.
public sealed class GetBuyerGiftPurchaseHandlerTests
{
    private static readonly DateTimeOffset Paid = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _buyer = PlatformActorId.New();
    private readonly IMembershipPurchaseRepository _purchases = Substitute.For<IMembershipPurchaseRepository>();
    private readonly IMembershipGiftRepository _gifts = Substitute.For<IMembershipGiftRepository>();
    private DateTimeOffset _now = Paid.AddHours(1);

    private sealed class Clock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }

    private MembershipPurchase Asked(bool gift = true)
    {
        var plan = MembershipPlan.Create(_space, "8 занять", 8, false, 60, 160_000, giftValidMonths: 6);
        var purchase = gift
            ? MembershipPurchase.RequestGift(plan, MembershipClientId.New(), _buyer, "Марія", "Більше руху", Paid)
            : MembershipPurchase.Request(plan, MembershipClientId.New(), Paid);
        _purchases.FindAsync(purchase.Id, _space, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchase;
    }

    private MembershipGift Issued(MembershipPurchase purchase)
    {
        var gift = purchase.IssueGift(GiftCode.New(), Paid, TimeZoneInfo.Utc, Paid);
        _gifts.FindByPurchaseAsync(_space, purchase.Id.Value, Arg.Any<CancellationToken>()).Returns(gift);
        return gift;
    }

    private Task<BuyerGiftPurchase?> Read(MembershipPurchase purchase, PlatformActorId? who = null, MembershipPlanId? plan = null) =>
        new GetBuyerGiftPurchaseQueryHandler(_purchases, _gifts, new Clock(() => _now)).HandleAsync(
            new GetBuyerGiftPurchaseQuery(_space, purchase.Id, plan ?? purchase.PlanId, who ?? _buyer), CancellationToken.None);

    [Fact]
    public async Task BeforeTheMoneyLands_ThereIsThePurchaseAndItsWords_AndNoCode()
    {
        var purchase = Asked();

        var view = await Read(purchase);

        Assert.Equal(("Марія", "Більше руху", 6), (view!.Purchase.Gift!.RecipientName, view.Purchase.Gift.Wish, view.Purchase.Gift.ValidMonths));
        Assert.Null(view.Gift);
    }

    [Fact]
    public async Task OnceIssued_TheBuyerReadsTheCode_AndItCanBeActivatedUntilItsLastMoment()
    {
        var purchase = Asked();
        var gift = Issued(purchase);

        var open = await Read(purchase);
        _now = gift.ValidUntil.AddSeconds(1);
        var past = await Read(purchase);

        Assert.Equal(gift.Code.Value, open!.Gift!.Code);
        Assert.True(open.Gift.CanBeActivated);
        Assert.False(past!.Gift!.CanBeActivated);
    }

    [Fact]
    public async Task AnActivatedGift_CanNoLongerBeActivated()
    {
        var purchase = Asked();
        var gift = Issued(purchase);
        gift.Activate(PlatformActorId.New(), MembershipId.New(), _now);

        Assert.False((await Read(purchase))!.Gift!.CanBeActivated);
    }

    [Fact]
    public async Task TheBuyersList_SaysWhatEachGiftGives_AndOnlyAnUnactivatedOneCanBeOpened()
    {
        var paid = Asked();
        var pending = Asked();
        var gift = Issued(paid);
        PlatformActorId buyer = _buyer;
        _purchases.GetGiftsOfBuyerAsync(buyer, Arg.Any<IReadOnlyCollection<MembershipPurchaseId>>(), Arg.Any<CancellationToken>()).Returns([paid, pending]);
        _gifts.GetByPurchasesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([gift]);
        var handler = new GetBuyerGiftsQueryHandler(_purchases, _gifts, new Clock(() => _now));
        var query = new GetBuyerGiftsQuery(buyer, [paid.Id, pending.Id]);

        var open = await handler.HandleAsync(query, CancellationToken.None);
        _now = gift.ValidUntil.AddSeconds(1);
        var past = await handler.HandleAsync(query, CancellationToken.None);

        Assert.Equal([(paid.Id.Value, "Марія", 8, true), (pending.Id.Value, "Марія", 8, false)], open.Select(g => (g.PurchaseId, g.RecipientName, g.VisitCount, g.CanBeActivated)));
        Assert.All(past, g => Assert.False(g.CanBeActivated));
    }

    [Fact]
    public async Task AnyoneElse_AnotherPlan_OrAnOrdinaryPurchase_ReadsNothing()
    {
        var purchase = Asked();
        Issued(purchase);

        Assert.Null(await Read(purchase, who: PlatformActorId.New()));
        Assert.Null(await Read(purchase, plan: MembershipPlanId.New()));
        Assert.Null(await Read(Asked(gift: false)));
    }
}
