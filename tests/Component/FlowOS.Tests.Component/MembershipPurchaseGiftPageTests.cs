// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Drafts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

/// <summary>D52-X39 (#11551) — «У подарунок» on the purchase page: the form, its sign-in, the unfinished payment and the buyer's three readings of a gift, per boards BuyPlanGift*, GiftPaying, GiftPayCancelled, GiftBought.</summary>
public sealed partial class MembershipPurchasePageTests
{
    private const string GiftCodeValue = "abcdefghij0123456789AB";

    private static MembershipPlanDto GiftPlan() => ActivePlan() with { GiftValidMonths = 6 };

    private FakeDrafts GiftSaleSetUp()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MembershipsGift));
        JSInterop.Mode = JSRuntimeMode.Loose;   // a refused form asks form-order.js which field is first (FlowFormSummary)
        var drafts = new FakeDrafts();
        Services.AddScoped<IDraftStore>(_ => drafts);
        return drafts;
    }

    private (IRenderedComponent<FlowOS.Web.Components.Pages.Public.MembershipPurchasePage> Cut, NavigationManager Nav) RenderGiftPage(
        FakePurchaseClient client, System.Security.Claims.ClaimsPrincipal user, string query = "?gift=1")
        => RenderPage(client, user, query: query);

    private static MembershipPurchaseDto GiftPurchase(MembershipPurchaseStatus status, Guid? id = null) =>
        Purchase(status, id) with
        {
            Gift = new MembershipPurchaseGiftDto("Марія", "Більше руху", 6),
            RequestedAt = new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero),
        };

    private static void TypeGift(IRenderedComponent<FlowOS.Web.Components.Pages.Public.MembershipPurchasePage> cut, string name, string wish = "")
    {
        cut.Find("input[name=gift-recipient]").Change(name);
        cut.Find("textarea[name=gift-wish]").Change(wish);
    }

    [Fact]
    public void FlagOff_NoGiftChoice_AndTheGiftAddressIsTheOrdinaryOne()
    {
        var client = new FakePurchaseClient { Plan = GiftPlan() };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll(".mp-tabs"));
        Assert.NotEmpty(cut.FindAll(".mp-whom"));
    }

    [Fact]
    public void APlanNotSoldAsAGift_HasNoChoice()
    {
        GiftSaleSetUp();

        var (cut, _) = RenderGiftPage(new FakePurchaseClient(), SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll(".mp-tabs"));
        Assert.Empty(cut.FindAll("[data-testid=gift-terms]"));
    }

    [Fact]
    public void TheGiftTab_AsksForAName_AWish_AndTakesCardOnly()
    {
        GiftSaleSetUp();
        var client = new FakePurchaseClient { Plan = GiftPlan(), AcceptsOnSite = true };
        var (cut, _) = RenderGiftPage(client, SignedInClient(), query: "");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-tabs")));
        Assert.Equal(2, cut.FindAll(".mp-ways [role=radio]").Count);

        cut.FindAll(".mp-tabs [role=radio]")[1].Click();

        Assert.Equal("8 classes as a gift", cut.Find(".mp-offer-title").TextContent);
        Assert.EndsWith("60 days", cut.Find(".mp-priceline").TextContent);
        Assert.Single(cut.FindAll(".mp-ways [role=radio]"));
        Assert.NotNull(cut.FindComponent<PurchaseConsent>().FindComponent<AdPrivacyLink>());
        Assert.Empty(cut.FindAll(".mp-whom"));
        Assert.Contains("the recipient", cut.Find("[data-testid=gift-terms]").TextContent);
        cut.Find("input[name=gift-recipient]").Change("Марія");
        Assert.Contains("when Марія activates it", cut.Find("[data-testid=gift-terms]").TextContent);
    }

    [Fact]
    public void PayingForAGift_AsksForAGift_AndTheReceiptSaysWhatWasPrepaid()
    {
        GiftSaleSetUp();
        var client = new FakePurchaseClient { Plan = GiftPlan() };
        var (cut, _) = RenderGiftPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=gift-recipient]")));
        TypeGift(cut, "  Марія ", "Більше руху");

        cut.Find(".mp-foot .mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-pay-form")));
        Assert.Equal(("Марія", "Більше руху", ActorId), (client.RequestedGift!.RecipientName, client.RequestedGift.Wish, client.RequestedGift.Buyer.Value));
        Assert.Equal("Передплата за послуги: абонемент Абонемент 8 (подарунок)", client.StartedDescription);
        Assert.True(cut.Find("input[name=gift-recipient]").HasAttribute("readonly"));
        Assert.Equal(client.LastRequestedPurchaseId, Assert.Single(AdConversions.Requested).PurchaseId);
    }

    // D52-X66b (#12216) — a gift is paid only by card, so its payer has no on-site way: at the space's online-payment limit the card stays,
    // and the checkout says it is a gift, which is what lets it through the limit (MembershipPurchaseClient → OnSiteAlternative false).
    [Fact]
    public void AtTheOnlineLimit_AGiftStillPaysByCard_AndItsCheckoutSaysItIsAGift()
    {
        GiftSaleSetUp();
        var client = new FakePurchaseClient { Plan = GiftPlan(), AcceptsOnSite = true, OnlineLimitReached = true };
        var (cut, _) = RenderGiftPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=gift-recipient]")));
        TypeGift(cut, "Марія", "Більше руху");

        cut.Find(".mp-foot .mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-pay-form")));
        Assert.NotNull(client.StartedOrderId);
        Assert.True(client.StartedAsGift);
    }

    [Theory]
    [InlineData("", 0, "Say who the gift is for")]
    [InlineData("Марія", 201, "Up to 200 characters · now 201")]
    public void AFieldThatCannotBeSold_SaysSoUnderItself_AndNothingIsAsked(string name, int wishLength, string message)
    {
        GiftSaleSetUp();
        var client = new FakePurchaseClient { Plan = GiftPlan() };
        var (cut, _) = RenderGiftPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=gift-recipient]")));
        TypeGift(cut, name, new string('а', wishLength));

        cut.Find(".mp-foot .mp-buy").Click();

        cut.WaitForAssertion(() => Assert.Contains(message, cut.Find(".gift-fields").TextContent));
        Assert.Null(client.RequestedGift);
    }

    [Fact]
    public void AnAnonymousBuyer_FillsTheForm_AndSignsInAtThePayKey_WithTheWordsKeptInTheTab()
    {
        var drafts = GiftSaleSetUp();
        var client = new FakePurchaseClient { Plan = GiftPlan() };
        var (cut, nav) = RenderGiftPage(client, AnonymousVisitor());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=gift-recipient]")));
        Assert.DoesNotContain("sign-in", nav.Uri);
        TypeGift(cut, "Марія", "Більше руху");

        cut.Find(".mp-foot .mp-buy").Click();

        cut.WaitForAssertion(() => Assert.Contains("/account/sign-in?returnUrl=", nav.Uri));
        Assert.Contains(Uri.EscapeDataString($"/s/{Slug}/buy/{PlanId}?gift=1"), nav.Uri);
        Assert.DoesNotContain(Uri.EscapeDataString("Марія"), nav.Uri);
        Assert.Contains("RecipientName", drafts.Kept[(Guid.Empty, "gift-buy", PlanId.ToString())]);
        Assert.Null(client.RequestedGift);
    }

    [Fact]
    public void AnAnonymousBuyer_ChoosingForMe_IsSentToSignIn()
    {
        GiftSaleSetUp();
        var (cut, nav) = RenderGiftPage(new FakePurchaseClient { Plan = GiftPlan() }, AnonymousVisitor());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-tabs")));

        cut.FindAll(".mp-tabs [role=radio]")[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("/account/sign-in?returnUrl=", nav.Uri));
        Assert.DoesNotContain("gift%3D1", nav.Uri);
    }

    [Fact]
    public void BackFromSignIn_TheWordsAreInTheFields_SaidOnce_AndDroppedFromTheTab()
    {
        var drafts = GiftSaleSetUp();
        drafts.Kept[(Guid.Empty, "gift-buy", PlanId.ToString())] = """{"RecipientName":"Марія","Wish":"Більше руху"}""";

        var (cut, _) = RenderGiftPage(new FakePurchaseClient { Plan = GiftPlan() }, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-restored]")));
        Assert.Equal("Марія", cut.Find("input[name=gift-recipient]").GetAttribute("value"));
        Assert.Contains("Більше руху", cut.Find("textarea[name=gift-wish]").TextContent);
        Assert.Empty(drafts.Kept);
    }

    [Fact]
    public void AnUnfinishedGiftPayment_OpensOnTheGift_WithItsWords_AndContinuesTheSamePayment()
    {
        GiftSaleSetUp();
        var open = GiftPurchase(MembershipPurchaseStatus.Requested);
        var client = new FakePurchaseClient
        {
            Plan = GiftPlan(),
            LatestPurchase = open,
            ResumeResult = new LiqPayCheckoutResult("data", "signature", Guid.NewGuid()),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-resume]")));
        Assert.Equal("Марія", cut.Find("input[name=gift-recipient]").GetAttribute("value"));
        Assert.True(cut.Find("input[name=gift-recipient]").HasAttribute("readonly"));
        Assert.StartsWith("Continue paying", cut.Find(".mp-pay-form .mp-buy").TextContent);
        Assert.Contains(open.Id.ToString(), client.ResumedOrderId);

        cut.FindAll(".mp-tabs [role=radio]")[0].Click();

        Assert.Empty(cut.FindAll(".mp-pay-form"));
        Assert.NotEmpty(cut.FindAll(".mp-whom"));
    }

    [Fact]
    public void FlagOff_AnUnfinishedGiftPayment_IsNeverResumedAsTheBuyersOwnMembership()
    {
        var client = new FakePurchaseClient
        {
            Plan = GiftPlan(),
            LatestPurchase = GiftPurchase(MembershipPurchaseStatus.Requested),
            ResumeResult = new LiqPayCheckoutResult("data", "signature", Guid.NewGuid()),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-whom")));
        Assert.Null(client.ResumedOrderId);
    }

    [Fact]
    public void AClosedSpace_ShowsTheGiftForm_WithTheReason_AndTheKeyOff()
    {
        GiftSaleSetUp();

        var (cut, _) = RenderGiftPage(new FakePurchaseClient { Plan = GiftPlan(), IsBookingOpen = false }, AnonymousVisitor());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-closed]")));
        Assert.Contains("My Studio is not taking new memberships", cut.Find("[data-testid=gift-closed]").TextContent);
        Assert.True(cut.Find(".mp-foot .mp-buy").HasAttribute("disabled"));
    }

    [Fact]
    public void OnAClosedSpace_ChoosingForMe_TellsItIsClosed_WithoutASignIn_AndTheGiftIsOneTapBack()
    {
        GiftSaleSetUp();
        var (cut, nav) = RenderGiftPage(new FakePurchaseClient { Plan = GiftPlan(), IsBookingOpen = false }, AnonymousVisitor());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-closed]")));

        cut.FindAll(".mp-tabs [role=radio]")[0].Click();

        Assert.NotEmpty(cut.FindAll(".mp-refusal"));
        Assert.DoesNotContain("sign-in", nav.Uri);
        cut.FindAll(".mp-tabs [role=radio]")[1].Click();
        Assert.NotEmpty(cut.FindAll("[data-testid=gift-closed]"));
    }

    [Fact]
    public void BackFromTheProvider_WhileTheMoneyIsOnItsWay_NoLinkAndNoQr()
    {
        var purchase = GiftPurchase(MembershipPurchaseStatus.Requested);
        var client = new FakePurchaseClient { Plan = GiftPlan(), GiftView = new BuyerGiftPurchase(purchase, null) };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchase.Id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-paying]")));
        Assert.Equal("/me/payments", cut.Find(".mp-foot a").GetAttribute("href"));
        Assert.Contains("To: Марія · valid until 26 May 2027", cut.Find("[data-testid=gift-card]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=gift-link]"));
        Assert.Equal(ActorId, client.GiftViewAskedFor!.Value.Buyer.Value);
    }

    [Fact]
    public void ACancelledGiftPayment_TriesAgainWithTheSameWords()
    {
        GiftSaleSetUp();
        var purchase = GiftPurchase(MembershipPurchaseStatus.Cancelled);
        var client = new FakePurchaseClient { Plan = GiftPlan(), GiftView = new BuyerGiftPurchase(purchase, null) };
        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchase.Id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-cancelled]")));

        cut.Find(".mp-foot .mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-pay-form")));
        Assert.Equal(("Марія", "Більше руху"), (client.RequestedGift!.RecipientName, client.RequestedGift.Wish));
        Assert.Equal("Марія", cut.Find("input[name=gift-recipient]").GetAttribute("value"));
    }

    // The plan withdrawn after the money moved takes nothing back from the buyer; the code travels only inside the link and the QR.
    [Fact]
    public void APaidGift_IsReadyWithItsQrAndLink_EvenForAWithdrawnPlan_AndTheCodeIsNotWrittenOut()
    {
        var purchase = GiftPurchase(MembershipPurchaseStatus.Completed);
        var gift = new BuyerGiftDto(GiftCodeValue, new DateTimeOffset(2027, 5, 26, 20, 59, 59, TimeSpan.Zero), CanBeActivated: true);
        var client = new FakePurchaseClient { Plan = GiftPlan() with { IsActive = false }, GiftView = new BuyerGiftPurchase(purchase, gift) };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchase.Id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=gift-link]")));
        Assert.Contains("«Більше руху»", cut.Find("[data-testid=gift-card]").TextContent);
        Assert.NotNull(cut.Find("[data-testid=gift-link] svg path").GetAttribute("d"));
        Assert.EndsWith("/gift/…", cut.Find(".gift-link__url").TextContent);
        Assert.DoesNotContain(GiftCodeValue, cut.Markup);
    }

    [Fact]
    public void AGiftThatCanNoLongerBeActivated_MakesNoClaim()
    {
        var purchase = GiftPurchase(MembershipPurchaseStatus.Completed);
        var gift = new BuyerGiftDto(GiftCodeValue, new DateTimeOffset(2027, 5, 26, 20, 59, 59, TimeSpan.Zero), CanBeActivated: false);
        var client = new FakePurchaseClient { Plan = GiftPlan(), LatestPurchase = purchase, PurchaseById = purchase, GiftView = new BuyerGiftPurchase(purchase, gift) };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchase.Id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll("[data-testid=gift-link], .mp-plan-card"));
    }

    private sealed class FakeDrafts : IDraftStore
    {
        public Dictionary<(Guid, string, string), string> Kept { get; } = [];

        public string FieldKey(Guid actorId, string screen, string obj) => $"{actorId}|{screen}|{obj}";

        public ValueTask<string?> LoadAsync(Guid actorId, string screen, string obj) => ValueTask.FromResult(Kept.GetValueOrDefault((actorId, screen, obj)));

        public ValueTask<bool> SaveAsync(Guid actorId, string screen, string obj, string value, DraftFieldAttributes field)
        {
            Kept[(actorId, screen, obj)] = value;
            return ValueTask.FromResult(true);
        }

        public ValueTask ClearAsync(Guid actorId, string screen, string obj)
        {
            Kept.Remove((actorId, screen, obj));
            return ValueTask.CompletedTask;
        }
    }

    // #14120 — their own unpaid purchase is not hidden by a gift begun after it.
    [Fact]
    public void WithANewerGiftUnpaid_TheirOwnPaymentIsTheOneContinued()
    {
        GiftSaleSetUp();
        var own = Purchase(MembershipPurchaseStatus.Requested);
        var client = new FakePurchaseClient
        {
            Plan = GiftPlan(),
            LatestPurchase = own,
            LatestGift = GiftPurchase(MembershipPurchaseStatus.Requested),
            ResumeResult = new LiqPayCheckoutResult("resumed-data", "resumed-signature", Guid.NewGuid()),
        };

        var (cut, _) = RenderGiftPage(client, SignedInClient(), query: "");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action*='liqpay']")));
        Assert.Equal($"membership-purchase-{own.Id}", client.ResumedOrderId);
    }

    [Fact]
    public void BackFromTheBank_WithANewerGift_TheirOwnPurchaseIsToldBought()
    {
        GiftSaleSetUp();
        var own = Purchase(MembershipPurchaseStatus.Completed, membershipId: Guid.NewGuid());
        var client = new FakePurchaseClient
        {
            Plan = GiftPlan(),
            LatestPurchase = own,
            LatestGift = GiftPurchase(MembershipPurchaseStatus.Requested),
            PurchaseById = own,
        };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: own.Id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-onward")));
        Assert.Empty(cut.FindAll(".mp-buy"));
    }

    // Opened on the gift, the page has not looked at their own purchase yet: «Собі» continues it instead of opening another.
    [Fact]
    public void FromTheGiftTab_MyOwnUnpaidPurchaseIsContinued_NotBoughtAgain()
    {
        GiftSaleSetUp();
        var own = Purchase(MembershipPurchaseStatus.Requested);
        var client = new FakePurchaseClient
        {
            Plan = GiftPlan(),
            LatestPurchase = own,
            ResumeResult = new LiqPayCheckoutResult("resumed-data", "resumed-signature", Guid.NewGuid()),
        };
        var (cut, _) = RenderGiftPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=gift-recipient]")));
        Assert.Null(client.ResumedOrderId);

        cut.FindAll(".mp-tabs [role=radio]")[0].Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action*='liqpay']")));
        Assert.Equal($"membership-purchase-{own.Id}", client.ResumedOrderId);
        Assert.Null(client.StartedOrderId);
    }
}
