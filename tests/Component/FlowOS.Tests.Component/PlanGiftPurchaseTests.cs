// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #14033 (boards BuyPlanGift, GiftPaying, GiftPayCancelled, GiftBought) — a plan bought as a gift in the app: the words are typed here, the card is paid on the site, and what came of it is the server's word.
public sealed class PlanGiftPurchaseTests : FlowOSTestContext
{
    private readonly IPlanOfferClient _client = Substitute.For<IPlanOfferClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly Guid _plan = Guid.NewGuid();
    private readonly List<string> _web = [];
    private readonly ScreenReturn _return = new();
    private readonly InstantClock _clock = new();

    public PlanGiftPurchaseTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_client);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    private string Page => $"/s/lotus/buy/{_plan}?gift=1";

    private PlanOfferDto Offer(PlanGiftDto? gift = null) => new(
        "Простір Дихання", new MembershipPlanDto(_plan, "Абонемент 8", 8, false, 30, 240_000, true, GiftValidMonths: 6), IsOpen: true, OpensAtUtc: null,
        AcceptsAtTheSpace: true, AcceptsCard: true, IsGiftable: true, "Олена Коваль", "+380 ••• 1245", ActiveUntilUtc: null, Attempt: null, gift);

    private static PlanGiftDto Gift(string status = "Requested", bool cardBegun = true, string? code = null, long price = 240_000) => new(
        new MembershipPurchaseDto(Guid.NewGuid(), status, "Абонемент 8", 8, false, 30, price, null, RequestedAt: Now(), Gift: new MembershipPurchaseGiftDto("Оля", "З днем народження", 6)),
        cardBegun, code, code is null ? null : new DateTimeOffset(2027, 7, 12, 12, 0, 0, TimeSpan.Zero));

    private static DateTimeOffset Now() => new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private IRenderedComponent<PlanPurchase> Draw(PlanOfferDto offer, bool asGift = true, ScreenFailure? onFailure = null)
    {
        _client.GetAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).Returns(offer);
        return Render<PlanPurchase>(p => p
            .Add(x => x.ActorId, _actor.Value).Add(x => x.Space, "lotus").Add(x => x.PlanId, _plan).Add(x => x.AsGift, asGift)
            .AddCascadingValue(_return).AddCascadingValue(onFailure ?? (_ => false))
            .Add(x => x.OnBack, EventCallback.Factory.Create(this, () => { }))
            .Add(x => x.OnWeb, EventCallback.Factory.Create<string>(this, _web.Add)));
    }

    private void Sells(PlanGiftDto gift) =>
        _client.BuyAsGiftAsync(_actor, "lotus", _plan, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns(gift);

    private void Now(PlanGiftDto gift) =>
        _client.GetGiftAsync(_actor, "lotus", _plan, gift.Purchase.Id, Arg.Any<CancellationToken>()).Returns(gift);

    private static void Type(IRenderedComponent<PlanPurchase> cut, string recipient, string wish = "")
    {
        cut.Find("[name=gift-recipient]").Change(recipient);
        cut.Find("[name=gift-wish]").Change(wish);
    }

    private static void Tab(IRenderedComponent<PlanPurchase> cut, int index) => cut.FindAll(".mp-tabs [role=tab], .mp-tabs button")[index].Click();

    [Fact]
    public void TheTab_OpensTheForm_AndForOneselfReturns_WithTheWordsKept()
    {
        var cut = Draw(Offer(), asGift: false);
        Assert.NotEmpty(cut.FindAll(".mp-whom"));

        Tab(cut, 1);
        Assert.Empty(cut.FindAll(".mp-whom"));
        Type(cut, "Оля");
        Tab(cut, 0);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-whom")));
        Tab(cut, 1);

        Assert.Equal("Оля", cut.Find("[name=gift-recipient]").GetAttribute("value"));
        Assert.Empty(_web);
    }

    [Theory]
    [InlineData(" ", 0)]
    [InlineData("Оля", 201)]
    public void WordsThatCannotBeSold_AreRefusedHere(string recipient, int wish)
    {
        var cut = Draw(Offer());
        Type(cut, recipient, new string('я', wish));

        cut.Find(".mp-foot .mp-buy").Click();

        Assert.NotEmpty(cut.FindAll("[aria-invalid=true]"));
        Assert.Empty(_web);
        _client.DidNotReceiveWithAnyArgs().BuyAsGiftAsync(default, default!, default, default!, default, default);
    }

    [Fact]
    public void AGift_IsPaidOnTheSite_AndIsReadyWhenTheServerSaysSo()
    {
        var begun = Gift();
        Sells(begun);
        var cut = Draw(Offer());
        Type(cut, " Оля ", "З днем народження");

        cut.Find(".mp-foot .mp-buy").Click();

        _client.Received(1).BuyAsGiftAsync(_actor, "lotus", _plan, "Оля", "З днем народження", Arg.Any<CancellationToken>());
        Assert.Equal([Page], _web);
        Assert.NotEmpty(cut.FindAll("[data-testid=gift-paying]"));

        Now(begun);
        cut.InvokeAsync(_return.Tell);
        Assert.NotEmpty(cut.FindAll("[data-testid=gift-paying]"));

        Now(begun with { Purchase = begun.Purchase with { Status = "Completed" }, CardBegun = false, Code = "GIFT-CODE", ValidUntilUtc = new DateTimeOffset(2027, 7, 12, 12, 0, 0, TimeSpan.Zero) });
        cut.InvokeAsync(cut.Instance.LookAgain);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-bought]")));
        Assert.EndsWith("/gift/GIFT-CODE", cut.FindComponent<GiftLinkPanel>().Instance.Link);
        Assert.DoesNotContain("GIFT-CODE", cut.Markup);
    }

    [Fact]
    public void AGiftLeftUnpaid_IsAwaitedForAMoment_ThenContinuedWithItsWords()
    {
        var begun = Gift();
        Sells(begun);
        var cut = Draw(Offer());
        Type(cut, "Оля", "З днем народження");
        cut.Find(".mp-foot .mp-buy").Click();
        Now(begun);
        cut.InvokeAsync(_return.Tell);
        cut.WaitForAssertion(() => Assert.Equal(1, _clock.Waits));
        Assert.NotEmpty(cut.FindAll("[data-testid=gift-paying]"));

        _clock.Run();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-resume]")));
        Assert.Equal("Оля", cut.Find("[name=gift-recipient]").GetAttribute("value"));
        cut.Find(".mp-foot .mp-buy").Click();
        // As in PlanPurchaseTests: the press may wait for the screen to finish drawing.
        cut.WaitForAssertion(() => Assert.Equal([Page, Page], _web));
        _client.ReceivedWithAnyArgs(1).BuyAsGiftAsync(default, default!, default, default!, default, default);
    }

    [Fact]
    public async Task AGiftPaidAfterTheWaitHasEnded_IsReadyOnTheNextReturn_AndOneStillUnpaidStaysToBeContinued()
    {
        var begun = Gift();
        Sells(begun);
        var cut = Draw(Offer());
        Type(cut, "Оля", "З днем народження");
        cut.Find(".mp-foot .mp-buy").Click();
        Now(begun);
        _ = cut.InvokeAsync(_return.Tell);
        cut.WaitForAssertion(() => Assert.Equal(1, _clock.Waits));
        _clock.Run();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-resume]")));
        _client.ClearReceivedCalls();

        await cut.InvokeAsync(_return.Tell);
        _ = _client.Received(1).GetGiftAsync(_actor, "lotus", _plan, begun.Purchase.Id, Arg.Any<CancellationToken>());
        Assert.NotEmpty(cut.FindAll("[data-testid=gift-resume]"));
        Assert.Empty(cut.FindAll("[data-testid=gift-paying]"));

        Now(begun with { Purchase = begun.Purchase with { Status = "Completed" }, CardBegun = false, Code = "GIFT-CODE", ValidUntilUtc = Now().AddMonths(6) });
        _ = cut.InvokeAsync(_return.Tell);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-bought]")));
    }

    [Theory]
    [InlineData("Requested")]   // The bank refused the card, or the payment expired.
    [InlineData("Cancelled")]
    public void AGiftNotPaid_IsOfferedAgainWithItsWords(string status)
    {
        var begun = Gift();
        Sells(begun);
        var cut = Draw(Offer());
        Type(cut, "Оля", "З днем народження");
        cut.Find(".mp-foot .mp-buy").Click();

        Now(begun with { Purchase = begun.Purchase with { Status = status }, CardBegun = false });
        cut.InvokeAsync(_return.Tell);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-cancelled]")));
        cut.Find(".mp-foot .mp-buy").Click();

        cut.WaitForAssertion(() => Assert.Equal([Page, Page], _web));
        _client.Received(2).BuyAsGiftAsync(_actor, "lotus", _plan, "Оля", "З днем народження", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void AnUnfinishedGift_IsContinuedAtThePriceAgreed_NeverBoughtAnew()
    {
        var cut = Draw(Offer(Gift(price: 200_000)));

        Assert.NotEmpty(cut.FindAll("[data-testid=gift-resume]"));
        Assert.Equal("Оля", cut.Find("[name=gift-recipient]").GetAttribute("value"));
        Assert.True(cut.Find("[name=gift-recipient]").HasAttribute("readonly"));
        Assert.Contains(FlowOS.Web.Payments.PublicPriceDisplay.Format(200_000), cut.Find(".mp-foot .mp-buy").TextContent);
        cut.Find(".mp-foot .mp-buy").Click();

        Assert.Equal([Page], _web);
        _client.DidNotReceiveWithAnyArgs().BuyAsGiftAsync(default, default!, default, default!, default, default);
    }

    [Fact]
    public void APaidGiftNotMadeYet_IsSaidToBeProcessed_WithNothingToPay_UntilItIsReady()
    {
        var paid = Gift() with { Paid = true };
        var cut = Draw(Offer(paid));

        Assert.NotEmpty(cut.FindAll("[data-testid=gift-paying]"));
        Assert.Empty(cut.FindAll("button.mp-buy"));

        Now(paid with { Purchase = paid.Purchase with { Status = "Completed" }, CardBegun = false, Paid = false, Code = "GIFT-CODE", ValidUntilUtc = Now().AddMonths(6) });
        cut.InvokeAsync(_return.Tell);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-bought]")));
    }

    [Fact]
    public void AGiftPaidWhileTheScreenOfferedItAgain_DoesNotOpenThePayment()
    {
        Sells(Gift() with { Paid = true });
        var cut = Draw(Offer());
        Type(cut, "Оля");

        cut.Find(".mp-foot .mp-buy").Click();

        Assert.NotEmpty(cut.FindAll("[data-testid=gift-paying]"));
        Assert.Empty(_web);
    }

    [Fact]
    public void AClosedSpace_ShowsTheFormWithTheKeyOff_AndAPlanNotSoldAsAGiftIsOfferedForOneself()
    {
        var closed = Draw(Offer() with { IsOpen = false });
        Assert.NotEmpty(closed.FindAll("[data-testid=gift-closed]"));
        Assert.True(closed.Find(".mp-foot .mp-buy").HasAttribute("disabled"));

        Assert.NotEmpty(Draw(Offer() with { IsGiftable = false }).FindAll(".mp-whom"));
    }

    [Theory]
    [InlineData("membership.plan_not_giftable", "gift")]
    [InlineData("payment.provider_not_connected", "online payment")]
    public void ARefusal_IsSaidInTheWordsOfTheSite(string code, string said)
    {
        _client.BuyAsGiftAsync(_actor, "lotus", _plan, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException(code));
        var cut = Draw(Offer());
        Type(cut, "Оля");

        cut.Find(".mp-foot .mp-buy").Click();

        Assert.Contains(said, cut.Find(".mp-error-box").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.False(cut.Find(".mp-foot .mp-buy").HasAttribute("disabled"));
        Assert.Empty(_web);
    }

    [Fact]
    public void ANameTheServerRefuses_StandsAtItsField()
    {
        _client.BuyAsGiftAsync(_actor, "lotus", _plan, Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("gift.recipient_name_invalid"));
        var cut = Draw(Offer());
        Type(cut, "Оля");

        cut.Find(".mp-foot .mp-buy").Click();

        Assert.NotEmpty(cut.FindAll("[aria-invalid=true]"));
        Assert.Empty(cut.FindAll(".mp-error-box"));
    }
}
