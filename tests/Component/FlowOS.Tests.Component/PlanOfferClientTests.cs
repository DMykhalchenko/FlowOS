// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Errors;
using FlowOS.Web.Localization;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14003 — what the first-party API says of a plan and of the caller's own attempt at it.
public sealed class PlanOfferClientTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly TenantId _space = new(Guid.NewGuid());
    private readonly Guid _client = Guid.NewGuid();
    private readonly Guid _plan = Guid.NewGuid();
    private readonly IMembershipPurchaseClient _purchases = Substitute.For<IMembershipPurchaseClient>();
    private readonly IErrorPageIdentityClient _people = Substitute.For<IErrorPageIdentityClient>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();

    private PlanOfferClient Build(params ReleaseFlag[] releases)
    {
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(Arg.Any<ReleaseFlag>()).Returns(call => releases.Contains(call.Arg<ReleaseFlag>()));
        var services = new ServiceCollection().AddSingleton(_orders).AddSingleton(_payments).BuildServiceProvider();
        var request = new DefaultHttpContext { Request = { Scheme = "https", Host = new HostString("inner.example") } };
        var origin = Substitute.For<IPublicOrigin>();
        origin.Origin("https://inner.example/").Returns("https://flowos.example");
        return new PlanOfferClient(
            _purchases, _people, flags, services.GetRequiredService<IServiceScopeFactory>(), new HttpContextAccessor { HttpContext = request }, origin,
            new ServiceCollection().AddLogging().AddLocalization(o => o.ResourcesPath = "Resources").BuildServiceProvider().GetRequiredService<IStringLocalizer<PublicResource>>());
    }

    private void Space(bool open = true, bool desk = true, bool overLimit = false, MembershipPlanDto? plan = null) =>
        _purchases.GetPurchaseContextAsync("lotus", _plan, Arg.Any<PlatformActorId?>(), Arg.Any<CancellationToken>()).Returns(new StorefrontPurchaseContext(
            _space, "Простір", plan ?? new MembershipPlanDto(_plan, "Абонемент 8", 8, false, 30, 240_000, true, GiftValidMonths: 6, TermsText: "Пауза."), open, Now.AddDays(9), desk, overLimit));

    private MembershipPurchaseDto Bought(string status, Guid? membership = null, MembershipPurchaseGiftDto? gift = null)
    {
        var purchase = new MembershipPurchaseDto(Guid.NewGuid(), status, "Абонемент 8", 8, false, 30, 240_000, membership, Gift: gift);
        _purchases.FindClientIdAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(_client);
        _purchases.GetLatestPurchaseForPlanAsync(_space, _client, _plan, gift is not null, Arg.Any<CancellationToken>()).Returns(purchase);
        return purchase;
    }

    private void Owe(MembershipPurchaseDto purchase, bool checkoutOpened, bool refused = false, bool expired = false, bool again = false, bool paid = false)
    {
        var payer = PaymentClientId.ForCrmClient(_client);
        var reference = MembershipPurchaseOrderId.For(purchase.Id);
        var order = Order.Create(_space, ConnectionOwner.Studio(_space), payer, reference, 240_000, "Абонемент 8", Now);
        _orders.FindBySubjectRefAsync(_space, reference, Arg.Any<CancellationToken>()).Returns(order);
        Payment Opened() => Payment.Create(_space, order.Id, payer, reference, 240_000, "Абонемент 8", provider: PaymentProvider.Monobank);
        List<Payment> attempts = checkoutOpened ? [Opened()] : [];
        if (refused)
        {
            attempts[0].AttachMonobankInvoice(new MonobankInvoiceId("invoice-1"), "https://pay.example/1", Now);
            attempts[0].MarkFailedByMonobank("59", "{}", Now);
        }
        if (expired)
            attempts[0].Expire(Now);
        if (again)
            attempts.Add(Opened());
        if (paid)
        {
            attempts[^1].AttachMonobankInvoice(new MonobankInvoiceId("invoice-2"), "https://pay.example/2", Now);
            attempts[^1].MarkCompletedByMonobank("{}", Now);
        }
        _payments.GetByOrderAsync(order.Id, _space, Arg.Any<CancellationToken>()).Returns(attempts);
    }

    private Task<PlanOfferDto?> Read(params ReleaseFlag[] releases) => Build(releases).GetAsync(_actor, "lotus", _plan, CancellationToken.None);

    [Fact]
    public async Task APersonWhoOnlyLooks_GetsNoCardOfAClient()
    {
        Space();

        var offer = await Read();

        Assert.Null(offer!.Attempt);
        await _purchases.DidNotReceiveWithAnyArgs().ResolveClientIdAsync(default, default, default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnUnfinishedPurchase_IsACardBegun_OnlyWhenACheckoutWasOpened(bool checkoutOpened)
    {
        Space();
        Owe(Bought("Requested"), checkoutOpened);

        Assert.Equal(checkoutOpened, (await Read())!.Attempt!.CardBegun);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ACardThatCameToNothing_LeavesNoAttempt_UnlessAnotherPaymentGoesOn(bool anotherGoesOn, bool offeredAnew)
    {
        Space();
        Owe(Bought("Requested"), checkoutOpened: true, refused: true, again: anotherGoesOn);

        var attempt = (await Read())!.Attempt;

        Assert.Equal((offeredAnew, anotherGoesOn), (attempt is null, attempt?.CardBegun == true));
    }

    [Fact]
    public async Task APaymentLeftToExpire_LeavesNoAttempt()
    {
        Space();
        Owe(Bought("Requested"), checkoutOpened: true, expired: true);

        Assert.Null((await Read())!.Attempt);
    }

    [Fact]
    public async Task APaidPurchaseNotCompletedYet_IsToldPaid_NotLeftToTheDesk()
    {
        Space();
        Owe(Bought("Requested"), checkoutOpened: true, paid: true);

        Assert.True((await Read())!.Attempt is { CardBegun: true, Paid: true });
    }

    [Fact]
    public async Task AfterARefusedCard_TheDeskTakesANewPurchase()
    {
        Space();
        var refused = Bought("Requested");
        Owe(refused, checkoutOpened: true, refused: true);
        _purchases.ResolveClientIdAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(_client);
        var anew = refused with { Id = Guid.NewGuid() };
        _purchases.RequestPurchaseAsync(_space, _client, _plan, Arg.Any<CancellationToken>()).Returns(anew);

        var answer = await Build().BuyAtTheSpaceAsync(_actor, "lotus", _plan, CancellationToken.None);

        Assert.Equal((anew.Id, false), (answer!.Attempt!.Purchase.Id, answer.Attempt.CardBegun));
    }

    [Fact]
    public async Task AGiftSomebodyPaidFor_IsNotTheirPurchase()
    {
        Space();
        Bought("Requested", gift: new MembershipPurchaseGiftDto("Оля", null, 6));

        Assert.Null((await Read())!.Attempt);
    }

    // #14120 — the gift was begun after their own purchase: both are told, and the paid one stays told as bought.
    [Theory]
    [InlineData("Requested")]
    [InlineData("Completed")]
    public async Task ANewerGift_DoesNotHideTheirOwnPurchase(string status)
    {
        Space();
        var own = Bought(status);
        if (status == "Requested")
            Owe(own, checkoutOpened: true);
        var given = Bought("Requested", gift: new MembershipPurchaseGiftDto("Оля", null, 6));
        Owe(given, checkoutOpened: true);

        var offer = await Read(ReleaseFlags.MembershipsGift);

        Assert.Equal(own.Id, offer!.Attempt!.Purchase.Id);
        Assert.Equal(given.Id, offer.Gift!.Purchase.Id);
    }

    [Fact]
    public async Task WhatWaitsForItsRelease_IsNotTold()
    {
        Space();

        var before = await Read();
        Assert.Null(before!.Plan.TermsText);
        Assert.False(before.IsGiftable);

        var after = await Read(ReleaseFlags.MembershipsPlanTerms, ReleaseFlags.MembershipsGift);
        Assert.Equal("Пауза.", after!.Plan.TermsText);
        Assert.True(after.IsGiftable);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    public async Task ACard_IsLeftOutOnlyWhereTheLimitIsSpentAndTheDeskTakesMoney(bool desk, bool overLimit, bool card)
    {
        Space(desk: desk, overLimit: overLimit);

        Assert.Equal(card, (await Read())!.AcceptsCard);
    }

    [Fact]
    public async Task ARepeatedPress_AnswersThePurchaseThereIs()
    {
        Space();
        var open = Bought("Requested");
        Owe(open, checkoutOpened: false);

        var answer = await Build().BuyAtTheSpaceAsync(_actor, "lotus", _plan, CancellationToken.None);

        Assert.Equal(open.Id, answer!.Attempt!.Purchase.Id);
        await _purchases.DidNotReceiveWithAnyArgs().RequestPurchaseAsync(default, default, default, default);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ASpaceNotOpen_OrWithNoDesk_SellsNothingHere(bool open, bool desk)
    {
        Space(open, desk);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Build().BuyAtTheSpaceAsync(_actor, "lotus", _plan, CancellationToken.None));

        Assert.Equal("membership.plan_not_available", refused.Message);
        await _purchases.DidNotReceiveWithAnyArgs().RequestPurchaseAsync(default, default, default, default);
    }

    private Task<PlanCheckoutDto?> Pay() => Build().PayByCardAsync(_actor, "lotus", _plan, CancellationToken.None);

    private void OpensPayments(MembershipPurchaseDto made)
    {
        _purchases.ResolveClientIdAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(_client);
        _purchases.RequestPurchaseAsync(_space, _client, _plan, Arg.Any<CancellationToken>()).Returns(made);
        _purchases.StartCheckoutAsync(default, default, default!, default, default!, default!, default!, default!, default)
            .ReturnsForAnyArgs(new OnlineCheckoutResult(PaymentProvider.LiqPay, Guid.NewGuid(), "a+b=", "s/1", null));
    }

    // #14114 — the card: the purchase and its payment are opened by one press, and where the card is taken is answered.
    [Fact]
    public async Task ACard_OpensThePurchaseAndItsPayment_AndAnswersTheProvidersPage()
    {
        Space();
        var made = new MembershipPurchaseDto(Guid.NewGuid(), "Requested", "Абонемент 8", 8, false, 30, 240_000, null);
        OpensPayments(made);

        var checkout = await Pay();

        Assert.Equal("https://www.liqpay.ua/api/3/checkout?data=a%2Bb%3D&signature=s%2F1", checkout!.PayUrl);
        Assert.DoesNotContain("liqpay", checkout.ToString());
        await _purchases.Received(1).StartCheckoutAsync(
            _space, _actor, MembershipPurchaseOrderId.For(made.Id), 240_000, "Абонемент 8",
            $"https://flowos.example/payments/callback?tenantId={_space.Value}", "https://flowos.example/payments/mono/callback",
            $"https://flowos.example/s/lotus/buy/{_plan}?purchase={made.Id}", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACardBegun_IsContinued_AndNothingIsBoughtBeside()
    {
        Space();
        var open = Bought("Requested");
        Owe(open, checkoutOpened: true);
        _purchases.ResumeCheckoutAsync(_space, MembershipPurchaseOrderId.For(open.Id), Arg.Any<string>(), $"https://flowos.example/s/lotus/buy/{_plan}?purchase={open.Id}", Arg.Any<CancellationToken>())
            .Returns(new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), null, null, "https://pay.example/1"));

        Assert.Equal("https://pay.example/1", (await Pay())!.PayUrl);

        await _purchases.DidNotReceiveWithAnyArgs().RequestPurchaseAsync(default, default, default, default);
    }

    [Fact]
    public async Task WhatIsPaidAlready_OpensNoPayment()
    {
        Space();
        Owe(Bought("Requested"), checkoutOpened: true, paid: true);

        Assert.Equal(new PlanCheckoutDto(null), await Pay());

        await _purchases.DidNotReceiveWithAnyArgs().RequestPurchaseAsync(default, default, default, default);
        await _purchases.DidNotReceiveWithAnyArgs().ResumeCheckoutAsync(default, default!, default!, default!, default);
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task APlanNotSoldByCard_OpensNoPayment(bool open, bool active, bool overLimit)
    {
        Space(open, overLimit: overLimit, plan: new MembershipPlanDto(_plan, "Абонемент 8", 8, false, 30, 240_000, active));

        Assert.Equal("membership.plan_not_available", (await Assert.ThrowsAsync<InvalidOperationException>(Pay)).Message);

        await _purchases.DidNotReceiveWithAnyArgs().RequestPurchaseAsync(default, default, default, default);
    }

    // #14033 — the gift: bought with its payment opened, once, and told to its buyer only.
    private static readonly MembershipPurchaseGiftDto Words = new("Оля", "З днем народження", 6);

    private void SellsGifts(MembershipPurchaseDto made)
    {
        _purchases.ResolveClientIdAsync(_space, _actor, Arg.Any<CancellationToken>()).Returns(_client);
        _purchases.RequestGiftPurchaseAsync(_space, _client, _plan, Arg.Any<MembershipGiftIntent>(), Arg.Any<CancellationToken>()).Returns(made);
    }

    private Task<PlanGiftDto?> BuyGift(params ReleaseFlag[] releases) =>
        Build(releases).BuyAsGiftAsync(_actor, "lotus", _plan, "Оля", "З днем народження", CancellationToken.None);

    [Fact]
    public async Task AGift_IsBoughtWithItsWords_AndItsPaymentIsOpened()
    {
        Space();
        var made = new MembershipPurchaseDto(Guid.NewGuid(), "Requested", "Абонемент 8", 8, false, 30, 240_000, null, Gift: Words);
        SellsGifts(made);

        var gift = await BuyGift(ReleaseFlags.MembershipsGift);

        Assert.Equal((made.Id, true, null), (gift!.Purchase.Id, gift.CardBegun, gift.Code));
        await _purchases.Received(1).RequestGiftPurchaseAsync(_space, _client, _plan, new MembershipGiftIntent(_actor, "Оля", "З днем народження"), Arg.Any<CancellationToken>());
        await _purchases.Received(1).StartCheckoutAsync(
            _space, _actor, MembershipPurchaseOrderId.For(made.Id), 240_000, Arg.Is<string>(d => d.Contains("Абонемент 8") && d.Contains("подарунок")),
            $"https://flowos.example/payments/callback?tenantId={_space.Value}", "https://flowos.example/payments/mono/callback",
            $"https://flowos.example/s/lotus/buy/{_plan}?purchase={made.Id}", Arg.Any<CancellationToken>(), isGift: true);
    }

    [Theory]
    [InlineData(false, true)]   // The payment goes on: the same gift, whatever is typed now.
    [InlineData(true, false)]   // The bank refused the card: a new gift.
    public async Task AnUnfinishedGift_IsAnsweredAsItStands_UntilItsCardIsRefused(bool refused, bool same)
    {
        Space();
        var open = Bought("Requested", gift: Words);
        Owe(open, checkoutOpened: true, refused: refused);
        SellsGifts(open with { Id = Guid.NewGuid() });

        Assert.Equal(same, (await Read(ReleaseFlags.MembershipsGift))!.Gift?.Purchase.Id == open.Id);
        Assert.Equal(same, (await BuyGift(ReleaseFlags.MembershipsGift))!.Purchase.Id == open.Id);
        await _purchases.ReceivedWithAnyArgs(same ? 0 : 1).StartCheckoutAsync(default, default, default!, default, default!, default!, default!, default!, default);
    }

    [Theory]
    [InlineData(false, true, "membership.plan_not_giftable")]
    [InlineData(true, false, "membership.plan_not_available")]
    public async Task AGiftThatIsNotSold_IsRefused_AndNothingIsOpened(bool released, bool open, string code)
    {
        Space(open);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => released ? BuyGift(ReleaseFlags.MembershipsGift) : BuyGift());

        Assert.Equal(code, refused.Message);
        await _purchases.DidNotReceiveWithAnyArgs().RequestGiftPurchaseAsync(default, default, default, default!, default);
    }

    [Theory]
    [InlineData(true, "GIFT-CODE")]
    [InlineData(false, null)]
    public async Task TheCode_IsToldWhileTheGiftCanBeActivated_AndIsNeverWrittenOut(bool usable, string? told)
    {
        Space();
        var paid = new MembershipPurchaseDto(Guid.NewGuid(), "Completed", "Абонемент 8", 8, false, 30, 240_000, null, Gift: Words);
        _purchases.GetBuyerGiftPurchaseAsync(_space, paid.Id, _plan, _actor, Arg.Any<CancellationToken>())
            .Returns(new BuyerGiftPurchase(paid, new BuyerGiftDto("GIFT-CODE", Now.AddMonths(6), usable)));

        var gift = await Build().GetGiftAsync(_actor, "lotus", _plan, paid.Id, CancellationToken.None);

        Assert.Equal(told, gift!.Code);
        Assert.DoesNotContain("GIFT-CODE", gift.ToString());
        Assert.Null(await Build().GetGiftAsync(new PlatformActorId(Guid.NewGuid()), "lotus", _plan, paid.Id, CancellationToken.None));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task AGiftBeingPaid_IsToldApartFromOneTheBankRefused(bool refused, bool waits)
    {
        Space();
        var open = Bought("Requested", gift: Words);
        Owe(open, checkoutOpened: true, refused: refused);
        _purchases.GetBuyerGiftPurchaseAsync(_space, open.Id, _plan, _actor, Arg.Any<CancellationToken>()).Returns(new BuyerGiftPurchase(open, null));

        Assert.Equal(waits, (await Build().GetGiftAsync(_actor, "lotus", _plan, open.Id, CancellationToken.None))!.CardBegun);
    }

    // The callback settles the payment first, and the outbox makes the gift after it: in between the purchase is still Requested and nothing of it is pending.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // The first card was refused, the second one paid.
    public async Task APaidGiftNotMadeYet_GoesOn_AndIsNeverBoughtAnew(bool secondTry)
    {
        Space();
        var open = Bought("Requested", gift: Words);
        Owe(open, checkoutOpened: true, refused: secondTry, again: secondTry, paid: true);
        _purchases.GetBuyerGiftPurchaseAsync(_space, open.Id, _plan, _actor, Arg.Any<CancellationToken>()).Returns(new BuyerGiftPurchase(open, null));

        Assert.True(await Build().GetGiftAsync(_actor, "lotus", _plan, open.Id, CancellationToken.None) is { CardBegun: true, Paid: true, Code: null });
        Assert.True((await Read(ReleaseFlags.MembershipsGift))!.Gift is { Paid: true });
        Assert.Equal(open.Id, (await BuyGift(ReleaseFlags.MembershipsGift))!.Purchase.Id);
        await _purchases.DidNotReceiveWithAnyArgs().RequestGiftPurchaseAsync(default, default, default, default!, default);
        await _purchases.DidNotReceiveWithAnyArgs().StartCheckoutAsync(default, default, default!, default, default!, default!, default!, default!, default);
    }
}
