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

// #14003 (boards BuyPlan, BuyPlanTerms) — the app's screen of buying a plan of a space: «На місці» ends on it, a card is taken on the provider's page (#14114), and what came of it is the server's word.
public sealed class PlanPurchaseTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Until = new(2027, 3, 12, 12, 0, 0, TimeSpan.Zero);

    private readonly IPlanOfferClient _client = Substitute.For<IPlanOfferClient>();
    private readonly PlatformActorId _actor = new(Guid.NewGuid());
    private readonly Guid _plan = Guid.NewGuid();
    private const string PayUrl = "https://pay.example/1";
    private readonly List<string> _web = [];
    private readonly List<string> _paid = [];
    private readonly ScreenReturn _return = new();
    private readonly InstantClock _clock = new();
    private int _back;

    public PlanPurchaseTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_client);
        Services.AddSingleton<TimeProvider>(_clock);
        _client.PayByCardAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).Returns(new PlanCheckoutDto(PayUrl));
    }

    private PlanOfferDto Offer(PlanAttemptDto? attempt = null) => new(
        "Простір Дихання", new MembershipPlanDto(_plan, "Абонемент 8", 8, false, 30, 240_000, true), IsOpen: true, OpensAtUtc: null,
        AcceptsAtTheSpace: true, AcceptsCard: true, IsGiftable: false, "Олена Коваль", "+380 ••• 1245", ActiveUntilUtc: null, attempt);

    private static PlanAttemptDto Attempt(string status, bool cardBegun = false, DateTimeOffset? until = null, long price = 240_000) =>
        new(new MembershipPurchaseDto(Guid.NewGuid(), status, "Абонемент 8", 8, false, 30, price, null), cardBegun, until);

    private void Answer(PlanOfferDto? offer) => _client.GetAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).Returns(offer);

    private IRenderedComponent<PlanPurchase> Draw(ScreenFailure? onFailure = null) => Render<PlanPurchase>(p => p
        .Add(x => x.ActorId, _actor.Value).Add(x => x.Space, "lotus").Add(x => x.PlanId, _plan)
        .AddCascadingValue(_return).AddCascadingValue(onFailure ?? (_ => false))
        .Add(x => x.OnBack, EventCallback.Factory.Create(this, () => _back++))
        .Add(x => x.OnWeb, EventCallback.Factory.Create<string>(this, _web.Add))
        .Add(x => x.OnPayUrl, EventCallback.Factory.Create<string>(this, _paid.Add)));

    private static void Choose(IRenderedComponent<PlanPurchase> cut, string way) => cut.FindAll("[role=radio]").Single(r => r.TextContent.Contains(way)).Click();

    private void Return(IRenderedComponent<PlanPurchase> cut, PlanOfferDto offer)
    {
        Answer(offer);
        cut.InvokeAsync(_return.Tell);
    }

    [Fact]
    public void ThePlan_IsOfferedAsOnTheSite_AndBackIsTheHosts()
    {
        Answer(Offer() with { Plan = Offer().Plan with { TermsText = "Пауза до 14 днів." }, ActiveUntilUtc = Until });

        var cut = Draw();

        Assert.Equal("8 classes", cut.Find(".mp-offer-title").TextContent);
        Assert.Equal("Олена Коваль · ••• 12 45", cut.Find(".mp-whom-value").TextContent);
        Assert.Equal(["true", "false"], cut.FindAll("[role=radio]").Select(r => r.GetAttribute("aria-checked")));
        Assert.Equal("Пауза до 14 днів.", cut.Find(".mp-terms-list li").TextContent);
        Assert.Contains("12 March", cut.Find(".mp-remark").TextContent);
        cut.Find(".mp-back").Click();
        Assert.Equal(1, _back);
    }

    [Fact]
    public void AtTheSpace_IsBoughtHere_AndSaysOnlyThatThePaymentIsAwaited()
    {
        Answer(Offer());
        _client.BuyAtTheSpaceAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).Returns(Offer(Attempt("Requested")));
        var cut = Draw();

        Choose(cut, "On-site");
        cut.Find(".mp-buy").Click();

        Assert.Empty(_paid);
        Assert.NotEmpty(cut.FindAll(".mp-plan-card"));
        Assert.Empty(cut.FindAll(".is-acquired, .mp-acquired-mark, .mp-buy"));
        _client.Received(1).BuyAtTheSpaceAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void ACard_IsTakenOnTheProvidersPage_AndTheScreenSaysWhatTheServerSaysOnTheReturn()
    {
        Answer(Offer());
        var cut = Draw();

        cut.Find(".mp-buy").Click();
        Assert.Equal([PayUrl], _paid);
        Assert.Empty(_web);

        var paying = Attempt("Requested", cardBegun: true);
        Return(cut, Offer(paying));
        // The bank is yet to answer, or the page was closed unpaid: the same payment can be gone on with.
        cut.WaitForAssertion(() => Assert.Contains("processed", cut.Find(".mp-remark").TextContent, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(cut.FindAll(".mp-ways, .is-acquired"));
        cut.Find(".mp-buy").Click();
        // The screen may still be drawing on another thread, and the press then waits its turn.
        cut.WaitForAssertion(() => Assert.Equal([PayUrl, PayUrl], _paid));

        Return(cut, Offer(paying with { Purchase = paying.Purchase with { Status = "Completed" }, ValidUntilUtc = Until }));
        cut.WaitForAssertion(() => Assert.Contains("12 March", cut.Find(".is-acquired").TextContent));
        _client.DidNotReceiveWithAnyArgs().BuyAtTheSpaceAsync(default, default!, default, default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // A card payment begun before: the screen offers to go on with it, and the bank may have confirmed it meanwhile.
    public void APurchaseThatWaits_IsReadAgainWhenTheAppIsInFront_AndAnOfferIsNot(bool cardBegun)
    {
        Answer(Offer());
        var offered = Draw();
        offered.InvokeAsync(offered.Instance.LookAgain);
        _client.Received(1).GetAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>());

        Answer(Offer(Attempt("Requested", cardBegun)));
        var waiting = Draw();
        Answer(Offer(Attempt("Completed", until: Until)));
        waiting.InvokeAsync(waiting.Instance.LookAgain);

        waiting.WaitForAssertion(() => Assert.NotEmpty(waiting.FindAll(".is-acquired")));
    }

    // The money landed and the membership is a moment behind it.
    [Fact]
    public void APaidPurchaseNotCompletedYet_IsSaidToBeProcessed_WithNothingToPay()
    {
        Answer(Offer(Attempt("Requested", cardBegun: true) with { Paid = true }));

        var cut = Draw();

        Assert.Contains("processed", cut.Find(".mp-remark").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(cut.FindAll(".mp-buy, .mp-ways"));
    }

    [Fact]
    public void APaymentLeftUnpaid_IsAwaitedForAMoment_ThenNoLongerSaidToBeProcessed_AndTheNextReturnWaitsAnew()
    {
        Answer(Offer());
        var cut = Draw();
        cut.Find(".mp-buy").Click();

        Return(cut, Offer(Attempt("Requested", cardBegun: true)));
        cut.WaitForAssertion(() => Assert.Equal(1, _clock.Waits));
        Assert.NotEmpty(cut.FindAll(".mp-remark"));

        _clock.Run();
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".mp-remark")));
        Assert.NotEmpty(cut.FindAll(".mp-foot .mp-buy"));
        Assert.Equal(5, _clock.Waits);

        cut.Find(".mp-foot .mp-buy").Click();
        cut.WaitForAssertion(() => Assert.Equal([PayUrl, PayUrl], _paid));
        Return(cut, Offer(Attempt("Requested", cardBegun: true)));
        cut.WaitForAssertion(() => Assert.Equal(10, _clock.Waits));
    }

    [Fact]
    public void AWordOfTheBankThatComesAMomentLater_IsShownWithoutAnotherReturn()
    {
        Answer(Offer());
        var cut = Draw();
        cut.Find(".mp-buy").Click();
        var paying = Attempt("Requested", cardBegun: true);
        Return(cut, Offer(paying));
        cut.WaitForAssertion(() => Assert.Equal(1, _clock.Waits));

        Answer(Offer(paying with { Purchase = paying.Purchase with { Status = "Completed" }, ValidUntilUtc = Until }));
        _clock.Run();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".is-acquired")));
        Assert.Equal(1, _clock.Waits);
    }

    [Fact]
    public void ThePersonWhoCameBackWithoutPaying_IsOfferedThePlanStill()
    {
        Answer(Offer());
        var cut = Draw();
        cut.Find(".mp-buy").Click();

        Return(cut, Offer());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-ways")));
    }

    [Fact]
    public void ABegunPayment_IsContinuedAtThePriceAgreed_NeverStartedAnew()
    {
        Answer(Offer(Attempt("Requested", cardBegun: true, price: 200_000)));
        var cut = Draw();

        Assert.Empty(cut.FindAll(".mp-ways"));
        Assert.Contains(FlowOS.Web.Payments.PublicPriceDisplay.Format(200_000), cut.Find(".mp-buy").TextContent);
        cut.Find(".mp-buy").Click();

        Assert.Equal([PayUrl], _paid);
    }

    // The server made the purchase and the provider did not open its payment: nobody chose to pay at the space.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APaymentThatCannotBeOpened_IsToldBesideThePayKey(bool begunBefore)
    {
        Answer(Offer(begunBefore ? Attempt("Requested", cardBegun: true) : null));
        _client.PayByCardAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("payment.provider_not_connected"));
        var cut = Draw();
        if (!begunBefore)
            Answer(Offer(Attempt("Requested")));

        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.False(cut.Find(".mp-buy").HasAttribute("disabled"));
        Assert.Empty(_paid);
    }

    [Fact]
    public void PaidMeanwhile_NothingIsOpened_AndTheScreenSaysSo()
    {
        Answer(Offer(Attempt("Requested", cardBegun: true)));
        _client.PayByCardAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).Returns(new PlanCheckoutDto(null));
        var cut = Draw();
        Answer(Offer(Attempt("Requested", cardBegun: true) with { Paid = true }));

        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.Contains("processed", cut.Find(".mp-remark").TextContent, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(_paid);
    }

    [Fact]
    public void AnAttemptThatEndedBefore_IsNotNews_AndACancelledOneIsToldOnce()
    {
        var old = Attempt("Completed", until: Until);
        Answer(Offer(old));
        var cut = Draw();
        Assert.NotEmpty(cut.FindAll(".mp-ways"));

        cut.Find(".mp-buy").Click();
        Return(cut, Offer(Attempt("Cancelled")));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".mp-ways")));

        cut.Find(".mp-buy").Click();
        Assert.NotEmpty(cut.FindAll(".mp-ways"));
    }

    [Fact]
    public void WhereOnlyACardIsTaken_AnAttemptWithNoPayment_IsNoPurchaseAtTheDesk()
    {
        Answer(Offer(Attempt("Requested")) with { AcceptsAtTheSpace = false });

        var cut = Draw();

        Assert.Single(cut.FindAll("[role=radio]"));
        cut.Find(".mp-buy").Click();
        Assert.Equal([PayUrl], _paid);
    }

    [Fact]
    public void WhereNoCardIsTaken_TheOneWayIsTheDesk()
    {
        Answer(Offer() with { AcceptsCard = false });
        _client.BuyAtTheSpaceAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).Returns(Offer(Attempt("Requested")));
        var cut = Draw();

        Assert.Single(cut.FindAll("[role=radio]"));
        cut.Find(".mp-buy").Click();

        Assert.Empty(_paid);
        Assert.Empty(cut.FindAll(".mp-buy"));
    }

    [Fact]
    public void WhatIsNotSold_IsRefusedInTheWordsOfTheSite()
    {
        Answer(null);
        Assert.Contains("no such", Draw().Find(".mp-refusal").TextContent, StringComparison.OrdinalIgnoreCase);

        Answer(Offer() with { Plan = Offer().Plan with { IsActive = false } });
        Assert.Contains("no longer", Draw().Find(".mp-refusal").TextContent, StringComparison.OrdinalIgnoreCase);

        Answer(Offer() with { IsOpen = false, OpensAtUtc = Until });
        var closed = Draw();
        Assert.Contains("12 March", closed.Find(".mp-refusal").TextContent);
        Assert.Empty(closed.FindAll(".mp-buy"));
    }

    [Fact]
    public void AFailedRead_IsRepeated_AndASpentSessionIsTheHosts()
    {
        _client.GetAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("no network"));
        var cut = Draw();
        Assert.Contains("Something went wrong", cut.Find("[role=alert]").TextContent);   // #14028: this screen has no events to fail to load
        Answer(Offer(Attempt("Completed", until: Until)));
        cut.Find(".fer-retry").Click();
        Assert.NotEmpty(cut.FindAll(".mp-ways"));

        _client.GetAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("signed out"));
        Assert.Empty(Draw(_ => true).FindAll(".fer-retry"));
    }

    [Fact]
    public void ARefusedPurchase_IsReadAnew_AndSaid()
    {
        Answer(Offer());
        _client.BuyAtTheSpaceAsync(_actor, "lotus", _plan, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("membership.plan_not_available"));
        var cut = Draw();
        Choose(cut, "On-site");

        cut.Find(".mp-buy").Click();
        Assert.NotEmpty(cut.FindAll(".mp-error-box"));

        Answer(Offer() with { Plan = Offer().Plan with { IsActive = false } });
        cut.Find(".mp-buy").Click();
        Assert.Contains("no longer", cut.Find(".mp-refusal").TextContent, StringComparison.OrdinalIgnoreCase);
    }
}
