using FlowOS.BuildingBlocks.Application.Releases;
using System.Globalization;
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Memberships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3741 — the storefront membership purchase surface, against
/// docs/ui/pages/s/[Slug]/buy/[PlanId]/spec.md → Test plan.
///
/// <para>What is tested HERE is deliberately narrower than it looks: the ROUTING into each state, given a
/// plan, a purchase status and an owed order. The resume itself is already covered one layer down by
/// <c>ResumeLiqPayCheckoutHandlerTests</c> — including its non-vacuity control
/// (<c>TheEqualityAboveIsNotVacuous_ADifferentChargeProducesADifferentPayload</c>) — and mirroring that
/// template here would be a second guard on the same mechanism rather than coverage of this page.</para>
/// </summary>
public sealed partial class MembershipPurchasePageTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid PlanId = Guid.NewGuid();
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly Guid ClientId = Guid.NewGuid();

    private static MembershipPlanDto ActivePlan(long priceKopecks = 560_000) =>
        new(PlanId, "Абонемент 8", VisitCount: 8, IsUnlimited: false, ValidityDays: 60, priceKopecks, IsActive: true);

    private static MembershipPurchaseDto Purchase(
        MembershipPurchaseStatus status, Guid? id = null, long priceKopecks = 560_000, Guid? membershipId = null) =>
        new(id ?? Guid.NewGuid(), status.ToString(), "Абонемент 8", VisitCount: 8, IsUnlimited: false,
            ValidityDays: 60, priceKopecks, membershipId);

    private static ClaimsPrincipal SignedInClient() => new(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, ActorId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, ActorId.ToString()),
            new Claim(ClaimTypes.Email, "client@example.com"),
        ], "test"));

    private static ClaimsPrincipal AnonymousVisitor() => new(new ClaimsIdentity());

    private (IRenderedComponent<MembershipPurchasePage> Cut, NavigationManager Nav) RenderPage(
        FakePurchaseClient client, ClaimsPrincipal user, Guid? returnedPurchaseId = null, string? phoneMask = "••• 12 45", string displayName = "Anna K", string? query = null)
    {
        Services.AddScoped<IMembershipPurchaseClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Errors.IErrorPageIdentityClient>(_ => new FakeIdentity(displayName, phoneMask));

        var nav = Services.GetRequiredService<NavigationManager>();
        if (query is not null)
            nav.NavigateTo($"/s/{Slug}/buy/{PlanId}{query}");
        if (returnedPurchaseId is { } id)
            nav.NavigateTo($"/s/{Slug}/buy/{PlanId}?purchase={id}");

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<MembershipPurchasePage>(cps => cps
                .Add(p => p.Slug, Slug)
                .Add(p => p.PlanId, PlanId)));

        return (cut.FindComponent<MembershipPurchasePage>(), nav);
    }

    // ── The BuyPlan board (#9312) ────────────────────────────────────────────

    [Fact]
    public void Ready_ReadsAsTheBoard_TitlePriceLinePayerOneWayAndThePayKeyWithTheAmount()
    {
        var client = new FakePurchaseClient();

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Equal("8 classes", cut.Find(".mp-offer-title").TextContent);
        Assert.Contains("per visit", cut.Find(".mp-priceline").TextContent);
        Assert.StartsWith("Covers: ", cut.Find("[data-testid=plan-scope]").TextContent);
        Assert.Contains("Anna K", cut.Find(".mp-whom-value").TextContent);
        Assert.Contains("••• 12 45", cut.Find(".mp-whom-value").TextContent);
        Assert.Equal("/me/account", cut.Find(".mp-whom-change").GetAttribute("href"));
        Assert.Single(cut.FindAll("[role=radio]"));
        Assert.Contains("5", cut.Find(".mp-buy").TextContent);
        Assert.Contains("Pay", cut.Find(".mp-buy").TextContent);
    }

    // Board BuyPlanTerms (#10850): «Від простору» — the plan's own text, one bullet a line, before the way to pay, behind Release.Memberships.PlanTerms.
    private void PlanTermsOn() => Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MembershipsPlanTerms));

    [Fact]
    public void PlanTerms_TheSpacesTextIsShownBeforePayment_OneBulletALine_AndAsText()
    {
        PlanTermsOn();
        var client = new FakePurchaseClient { Plan = ActivePlan() with { TermsText = "Пауза до 14 днів.\r\n\r\n<b>Особистий</b> і не передається." } };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        var lines = cut.FindAll("[data-testid=plan-terms] + .mp-terms-list li").Select(li => li.TextContent).ToList();
        Assert.Equal(["Пауза до 14 днів.", "<b>Особистий</b> і не передається."], lines);
        Assert.Empty(cut.FindAll(".mp-terms-list b"));
        Assert.True(cut.Markup.IndexOf("plan-terms", StringComparison.Ordinal) < cut.Markup.IndexOf("mp-ways", StringComparison.Ordinal));
    }

    [Fact]
    public void PlanTerms_FlagOff_DrawsNothing()
    {
        var client = new FakePurchaseClient { Plan = ActivePlan() with { TermsText = "Умови." } };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll("[data-testid=plan-terms]"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \r\n ")]
    public void PlanTerms_APlanWithNoText_DrawsNothing(string? text)
    {
        PlanTermsOn();
        var client = new FakePurchaseClient { Plan = ActivePlan() with { TermsText = text } };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll("[data-testid=plan-terms]"));
    }

    // #11431 — the count in its Ukrainian form, the way the space page says it («2 заняття», not «2 занять»).
    [Theory]
    [InlineData(1, "1 заняття")]
    [InlineData(2, "2 заняття")]
    [InlineData(5, "5 занять")]
    [InlineData(21, "21 заняття")]
    public void TheTitle_SaysTheCountInItsUkrainianForm(int visits, string expected)
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try
        {
            var client = new FakePurchaseClient { Plan = ActivePlan() with { VisitCount = visits } };

            var (cut, _) = RenderPage(client, SignedInClient());

            cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
            Assert.Equal(expected, cut.Find(".mp-offer-title").TextContent);
            Assert.DoesNotContain("Занять:", cut.Markup);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
    }

    // ── The step's own frame (#10084, BuyPlan, D52-S8a) ─────────────────────

    [Fact]
    public void TheStep_DrawsNoPublicChrome_ItsFrameIsTheBoardsTopRow()
    {
        var layout = typeof(MembershipPurchasePage).GetCustomAttributes(typeof(LayoutAttribute), inherit: false)
            .Cast<LayoutAttribute>().Single().LayoutType;
        Assert.Equal("ReadingLayout", layout.Name);

        var (cut, _) = RenderPage(new FakePurchaseClient(), SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        var top = cut.Find(".mp-shell > .mp-top");
        Assert.Equal("‹ Back", top.QuerySelector(".mp-back")!.TextContent.Trim());
        Assert.Equal($"/s/{Slug}", top.QuerySelector(".mp-back")!.GetAttribute("href"));
        Assert.NotNull(top.QuerySelector(".mp-brand"));
        Assert.Empty(cut.FindAll("nav, footer, .breadcrumb"));
    }

    [Fact]
    public void TheTopRow_IsThereInEveryState_IncludingTheLoadingSkeleton()
    {
        var (cut, _) = RenderPage(new FakePurchaseClient { Plan = null }, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-refusal")));
        Assert.Single(cut.FindAll(".mp-top .mp-back"));
    }

    [Fact]
    public void ThePolicyLineAndThePayKey_AreTheLastBlockOfTheFrame_SoItAnchorsThemToTheFoot()
    {
        var (cut, _) = RenderPage(new FakePurchaseClient(), SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        var shell = cut.Find(".mp-shell");
        var foot = cut.Find(".mp-foot");
        Assert.Equal("mp-foot", shell.LastElementChild!.ClassList.Single());
        Assert.Equal(["mp-consent", "mp-buy"], foot.Children.Select(c => c.ClassList.First()));
    }

    [Fact]
    public void TheConsentLine_NamesTheSpacesRefundRules_AsTheBoardWords()
    {
        var (cut, _) = RenderPage(new FakePurchaseClient(), SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Equal("the space's refund rules", cut.Find(".mp-consent a[href='/refund-policy']").TextContent);
    }

    [Theory]
    [InlineData("+380 •• ••• 12 45", "Anna K · ••• 12 45")]
    [InlineData("•••• 5320", "Anna K · ••• 53 20")]
    [InlineData("••", "Anna K · ••")]
    public void TheContact_IsTheBoardsMask_LastFourDigitsInPairsWhateverTheNumbersCountry(string mask, string expected)
    {
        var (cut, _) = RenderPage(new FakePurchaseClient(), SignedInClient(), phoneMask: mask);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Equal(expected, cut.Find(".mp-whom-value").TextContent);
    }

    [Fact]
    public void TheContact_OfANamelessAccount_IsTheBoardsMaskToo()
    {
        var (cut, _) = RenderPage(new FakePurchaseClient(), SignedInClient(), phoneMask: null, displayName: "•••• 5320");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Equal("••• 53 20", cut.Find(".mp-whom-value").TextContent);
    }

    [Fact]
    public void Ready_OmitsThePerVisitFigure_WhenThePriceDoesNotDivideIntoWholeKopecks()
    {
        var client = new FakePurchaseClient { Plan = ActivePlan(priceKopecks: 560_001) };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.DoesNotContain("per visit", cut.Find(".mp-priceline").TextContent);
    }

    // ── The refusals ────────────────────────────────────────────────────────

    [Fact]
    public void AMissingPlan_ReadsNotFound_AndOffersTheWayBack()
    {
        var (cut, _) = RenderPage(new FakePurchaseClient { Plan = null }, SignedInClient());

        cut.WaitForAssertion(() => Assert.Contains("There is no such membership", cut.Find(".mp-refusal").TextContent));
        Assert.Empty(cut.FindAll(".mp-buy"));
        Assert.Equal($"/s/{Slug}", cut.Find(".mp-back").GetAttribute("href"));
    }

    [Fact]
    public void AnUnresolvableSlug_ReadsNotFound()
    {
        // PublicSurfaceExistenceMiddleware's 404 does NOT police this route — it matches only /s/{slug} and
        // /s/{slug}/classes, and answers the conversion routes through Blazor. So an unresolvable slug
        // arrives at the component, and the component is what must answer it.
        var (cut, _) = RenderPage(new FakePurchaseClient { Context = null }, SignedInClient());

        cut.WaitForAssertion(() => Assert.Contains("There is no such membership", cut.Find(".mp-refusal").TextContent));
        Assert.Empty(cut.FindAll(".mp-buy"));
    }

    [Fact]
    public void ACrossTenantPlanAndAMissingPlan_ReadIDENTICALLY()
    {
        // The point of the assertion: separating them would answer "does this studio have a plan with this
        // id" for anyone who asks. The command layer already makes the two indistinguishable; the page keeps
        // that property rather than undoing it. A cross-tenant plan does not resolve for THIS tenant, so the
        // client's answer for it is the same null a deleted plan produces.
        var (missing, _) = RenderPage(new FakePurchaseClient { Plan = null }, SignedInClient());
        var missingText = missing.Find(".mp-refusal").TextContent.Trim();

        // A fresh context, because the fake is registered per-render.
        using var second = new MembershipPurchasePageTests();
        var (crossTenant, _) = second.RenderPage(
            new FakePurchaseClient { Plan = null, PlanBelongsToAnotherTenant = true }, SignedInClient());
        var crossTenantText = crossTenant.Find(".mp-refusal").TextContent.Trim();

        Assert.Equal(missingText, crossTenantText);
    }

    [Fact]
    public void AWithdrawnPlan_GetsItsOwnMessage_NotTheNotFoundOne()
    {
        var withdrawn = ActivePlan() with { IsActive = false };
        var (cut, _) = RenderPage(new FakePurchaseClient { Plan = withdrawn }, SignedInClient());

        cut.WaitForAssertion(() =>
            Assert.Contains("no longer on sale", cut.Find(".mp-refusal").TextContent));
        Assert.DoesNotContain("There is no such membership", cut.Markup);
        Assert.Empty(cut.FindAll(".mp-buy"));
    }

    [Fact]
    public void AReturnedOwnPurchase_OfAPlanWithdrawnMeanwhile_IsStillRead_NotRefused()
    {
        var purchaseId = Guid.NewGuid();
        var purchase = Purchase(MembershipPurchaseStatus.Requested, purchaseId);
        var client = new FakePurchaseClient
        {
            Plan = ActivePlan() with { IsActive = false },
            PurchaseById = purchase,
            LatestPurchase = purchase,
        };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchaseId);

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".mp-refusal")));
        Assert.DoesNotContain("no longer on sale", cut.Markup);
        Assert.Equal(0, client.ClientsResolved);
    }

    [Fact]
    public void AReturnedPurchase_OfSomeoneWithNoClient_OnAWithdrawnPlan_StillReadsWithdrawn_AndMintsNoClient()
    {
        var purchaseId = Guid.NewGuid();
        var client = new FakePurchaseClient
        {
            Plan = ActivePlan() with { IsActive = false },
            PurchaseById = Purchase(MembershipPurchaseStatus.Requested, purchaseId),
            HasExistingClient = false,
        };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchaseId);

        cut.WaitForAssertion(() =>
            Assert.Contains("no longer on sale", cut.Find(".mp-refusal").TextContent));
        Assert.Equal(0, client.ClientsResolved);
    }

    [Fact]
    public void AClosedGate_StatesTheOpeningDate_AndOffersNoKeyInAnyBranch()
    {
        var client = new FakePurchaseClient
        {
            IsBookingOpen = false,
            BookingOpensAtUtc = new DateTimeOffset(2026, 8, 28, 0, 0, 0, TimeSpan.Zero),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.Contains("The space opens on", cut.Find(".mp-refusal").TextContent));
        Assert.Contains("28 August", cut.Find(".mp-refusal").TextContent);
        Assert.Empty(cut.FindAll(".mp-buy"));
    }

    [Fact]
    public void ATenantWithNoGate_ReachesReadyNormally()
    {
        // The control for the case above: without it, "no key rendered" passes for a page that renders no key
        // in any circumstance whatsoever.
        var (cut, _) = RenderPage(new FakePurchaseClient(), SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll(".mp-refusal"));
    }

    // ── The auth wall, and its ORDER ─────────────────────────────────────────

    [Fact]
    public void AnAnonymousVisitorOnALivePlan_IsSentToSignIn_WithAReturnUrlNamingThisRoute()
    {
        var (_, nav) = RenderPage(new FakePurchaseClient(), AnonymousVisitor());

        var expected = Uri.EscapeDataString($"/s/{Slug}/buy/{PlanId}");
        Assert.Contains("/account/sign-in", nav.Uri);
        Assert.Contains(expected, nav.Uri);
    }

    // #13717 — the redirect leaves before attribution.js runs, so the campaign travels on the sign-in address; the way back stays the plain
    // one, the only shape RegistrationReturnCookie carries for a new account.
    [Theory]
    [InlineData("", "")]
    [InlineData("?gclid=1&view=x", "")]
    [InlineData(
        "?utm_source=ig&utm_medium=paid&fbclid=abc&utm_campaign=syntez-2027-01&utm_content=v%201%26a&utm_term=yoga",
        "&utm_source=ig&utm_medium=paid&utm_campaign=syntez-2027-01&utm_content=v%201%26a&utm_term=yoga")]
    [InlineData("?utm_source=link&utm_medium=flowos&utm_source=ig", "&utm_source=link&utm_medium=flowos&utm_source=ig")]
    public void AnAnonymousVisitorFromACampaign_TakesTheUtmToSignIn_AndOnlyThem(string query, string carried)
    {
        var (_, nav) = RenderPage(new FakePurchaseClient(), AnonymousVisitor(), query: query);

        Assert.Equal(
            $"/account/sign-in?returnUrl={Uri.EscapeDataString($"/s/{Slug}/buy/{PlanId}")}{carried}",
            new Uri(nav.Uri).PathAndQuery);
    }

    [Fact]
    public void AnAnonymousVisitorOnAWithdrawnPlan_IsNOTRedirected_AndReadsTheRefusal()
    {
        // #3794's ordering, and the whole reason this route carries [AllowAnonymous] rather than [Authorize]:
        // the app's default policy would redirect before the component's code ran, and a visitor would be
        // asked to sign in only to be told the plan is not for sale. The refusals run FIRST.
        var withdrawn = ActivePlan() with { IsActive = false };
        var (cut, nav) = RenderPage(new FakePurchaseClient { Plan = withdrawn }, AnonymousVisitor());

        Assert.DoesNotContain("/account/sign-in", nav.Uri);
        cut.WaitForAssertion(() =>
            Assert.Contains("no longer on sale", cut.Find(".mp-refusal").TextContent));
    }

    // ── Ready, and the stacking line ─────────────────────────────────────────

    [Fact]
    public void AnExistingActiveMembership_RendersAsInformation_AndLeavesTheKeyLIVE()
    {
        var client = new FakePurchaseClient
        {
            UsableMembership = new MembershipDto(
                Guid.NewGuid(), ClientId, "Абонемент 8", RemainingVisits: 4, Status: "Active",
                ValidFrom: DateTimeOffset.UtcNow.AddDays(-10),
                ValidUntil: new DateTimeOffset(2026, 9, 14, 0, 0, 0, TimeSpan.Zero)),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.Contains("already have a membership active until", cut.Find(".mp-remark").TextContent));
        Assert.Contains("14 September", cut.Find(".mp-remark").TextContent);

        // The control that carries the whole point: stacking is allowed by owner ruling (#3732), so this line
        // must not become a refusal, a confirm dialog or a disabled key. Asserting only that the line renders
        // would pass for a page that renders it above a dead button.
        var key = cut.Find(".mp-buy");
        Assert.False(key.HasAttribute("disabled"));
    }

    [Fact]
    public void AFailingMembershipRead_RendersThePageWithoutTheLine_RatherThanBlockingThePurchase()
    {
        // Partial failure (spec → required states): an informational line is not worth a refusal.
        var client = new FakePurchaseClient { ThrowOnUsableMembership = true };
        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll(".mp-remark"));
    }

    // ── Resume-on-reload ─────────────────────────────────────────────────────

    [Fact]
    public void ARequestedPurchaseWithAnOwedOrder_LoadsStraightIntoPayRedirect()
    {
        var purchase = Purchase(MembershipPurchaseStatus.Requested);
        var client = new FakePurchaseClient
        {
            LatestPurchase = purchase,
            ResumeResult = new LiqPayCheckoutResult("resumed-data", "resumed-signature", Guid.NewGuid()),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action*='liqpay']")));
        Assert.Equal("resumed-data", cut.Find("input[name='data']").GetAttribute("value"));
        Assert.Empty(cut.FindAll(".mp-error-box"));
    }

    // #14003 — a begun monobank payment is the bank's own page, handed back; the buy key would have opened a second purchase beside it.
    [Fact]
    public void ABegunMonobankPayment_IsContinuedOnItsOwnPage_AndNoSecondPurchaseIsOffered()
    {
        var client = new FakePurchaseClient
        {
            LatestPurchase = Purchase(MembershipPurchaseStatus.Requested),
            ResumedMonobankPage = "https://pay.mbnk.biz/begun",
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.Equal("https://pay.mbnk.biz/begun", Assert.Single(cut.FindAll(".mp-buy")).GetAttribute("href")));
        Assert.Null(client.StartedOrderId);
    }

    [Fact]
    public void TheResumedCheckoutCarriesTheSAMEOrderReference_NotAFreshOne()
    {
        // A test asserting only "a form rendered" passes for the double-charge bug. An order's provider-facing
        // reference is unique per tenant (ADR-0017), so what makes the resume safe is that it asks for the
        // reference the attempt already has — the purchase's own subject ref — and never mints a second one.
        var purchase = Purchase(MembershipPurchaseStatus.Requested);
        var client = new FakePurchaseClient
        {
            LatestPurchase = purchase,
            ResumeResult = new LiqPayCheckoutResult("resumed-data", "resumed-signature", Guid.NewGuid()),
        };

        var (cut, _) = RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action*='liqpay']")));

        Assert.Equal($"membership-purchase-{purchase.Id}", client.ResumedOrderId);
        // And nothing opened a NEW checkout alongside it.
        Assert.Null(client.StartedOrderId);
    }

    [Fact]
    public void ACompletedPurchase_DoesNotDivertIntoResume()
    {
        // Nothing is left to pay, so diverting would attempt a second checkout against a settled order —
        // refused as payment.order_id_exists at best. On a cold load it falls through to Ready, where the key
        // stays live: buying a second pass of the same plan is permitted (#3732), and locking the page on an
        // old completed purchase would forbid exactly what that ruling allows.
        var client = new FakePurchaseClient
        {
            LatestPurchase = Purchase(MembershipPurchaseStatus.Completed, membershipId: Guid.NewGuid()),
            ResumeResult = new LiqPayCheckoutResult("should-not-be-used", "sig", Guid.NewGuid()),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll("form[action*='liqpay']"));
        Assert.Null(client.ResumedOrderId);
    }

    [Fact]
    public void ACancelledPurchase_DoesNotDivertIntoResume()
    {
        var client = new FakePurchaseClient
        {
            LatestPurchase = Purchase(MembershipPurchaseStatus.Cancelled),
            ResumeResult = new LiqPayCheckoutResult("should-not-be-used", "sig", Guid.NewGuid()),
        };

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll("form[action*='liqpay']"));
        Assert.Null(client.ResumedOrderId);
    }

    [Fact]
    public void AResumeThatRefusesOnTheStudiosCredential_ReportsItAndLeavesThePageUsable()
    {
        // This runs during the page's LOAD. Uncaught it takes the circuit down before anything renders, which
        // would leave a studio with an incomplete credential unable to show this page AT ALL to every client
        // holding an unpaid purchase — strictly worse than the bug the resume exists for.
        var client = new FakePurchaseClient
        {
            LatestPurchase = Purchase(MembershipPurchaseStatus.Requested),
            ResumeThrows = new InvalidOperationException("payment.provider_not_connected"),
        };
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() =>
            Assert.Contains("Online payment is unavailable right now", cut.Find(".mp-error-box").TextContent));
        Assert.NotEmpty(cut.FindAll(".mp-offer-head"));

        // #6252 — this refusal used to leave zero server-side trace: shown to the visitor, invisible in Loki.
        var record = Assert.Single(log.Records, r => r.Message.Contains("Membership purchase refused", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("payment.provider_not_connected", record.Message, StringComparison.Ordinal);
        Assert.Contains(PlanId.ToString(), record.Message, StringComparison.Ordinal);
    }

    // #6252 — the buy-time refusal was the other silent one: RequestPurchaseAsync/StartCheckoutAsync throws,
    // the error box shows the code, and nothing was ever logged.
    [Fact]
    public void ABuyThatRefuses_IsLoggedWithItsCodeAndThePlan()
    {
        var client = new FakePurchaseClient { StartThrows = new InvalidOperationException("payment.provider_not_connected") };
        var log = new CapturingLoggerProvider();
        Services.AddSingleton<ILoggerProvider>(log);

        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-error-box")));
        var record = Assert.Single(log.Records, r => r.Message.Contains("Membership purchase refused", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("payment.provider_not_connected", record.Message, StringComparison.Ordinal);
        Assert.Contains(PlanId.ToString(), record.Message, StringComparison.Ordinal);
    }

    // ── Returned ─────────────────────────────────────────────────────────────

    [Fact]
    public void AReturnedCompletedPurchase_StatesTheMembershipAndTheNextMove()
    {
        var purchaseId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var purchase = Purchase(MembershipPurchaseStatus.Completed, purchaseId, membershipId: membershipId);

        var client = new FakePurchaseClient
        {
            PurchaseById = purchase,
            LatestPurchase = purchase,
            AcquiredMembership = new MembershipDto(
                membershipId, ClientId, "Абонемент 8", RemainingVisits: 8, Status: "Active",
                ValidFrom: DateTimeOffset.UtcNow,
                ValidUntil: new DateTimeOffset(2026, 10, 11, 0, 0, 0, TimeSpan.Zero)),
        };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchaseId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-plan-card.is-acquired")));
        Assert.Contains("Your membership is active", cut.Markup);
        Assert.Contains("11 October", cut.Find(".mp-plan-card.is-acquired").TextContent);
        Assert.Equal($"/s/{Slug}/classes", cut.Find(".mp-onward").GetAttribute("href"));
    }

    [Fact]
    public void AReturnedRequestedPurchase_IsHonestlyInFlight_AndIsNeitherAnErrorNorASuccess()
    {
        var purchaseId = Guid.NewGuid();
        var purchase = Purchase(MembershipPurchaseStatus.Requested, purchaseId);
        var client = new FakePurchaseClient { PurchaseById = purchase, LatestPurchase = purchase };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchaseId);

        cut.WaitForAssertion(() => Assert.Contains("The payment is still being processed", cut.Find(".mp-remark").TextContent));
        Assert.Empty(cut.FindAll(".mp-error-box"));
        Assert.Empty(cut.FindAll(".mp-plan-card.is-acquired"));
        // Not a success claim, and no acquired mark.
        Assert.DoesNotContain("Your membership is active", cut.Markup);
    }

    [Fact]
    public void AReturnedCancelledPurchase_SaysNothingWasChargedAndOffersTheKeyAgain()
    {
        var purchaseId = Guid.NewGuid();
        var purchase = Purchase(MembershipPurchaseStatus.Cancelled, purchaseId);
        var client = new FakePurchaseClient { PurchaseById = purchase, LatestPurchase = purchase };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchaseId);

        cut.WaitForAssertion(() => Assert.Contains("Nothing was charged", cut.Find(".mp-remark").TextContent));
        // A fresh attempt is a new purchase, which the domain permits and which is the whole recovery.
        Assert.NotEmpty(cut.FindAll(".mp-buy"));
    }

    [Fact]
    public void ACancelledPurchaseIsNotReadAsSuccess_EvenThoughItsAttemptHasRESOLVED()
    {
        // MembershipPurchaseState.IsResolved is `Status != Requested`, so it answers "has this attempt
        // finished" — not "did it succeed". A page reading it as success shows a cancelled purchase as a
        // bought membership. This is that assertion, stated as its own case because the two readings are one
        // character apart in the source.
        var purchaseId = Guid.NewGuid();
        var purchase = Purchase(MembershipPurchaseStatus.Cancelled, purchaseId);
        var client = new FakePurchaseClient { PurchaseById = purchase, LatestPurchase = purchase };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: purchaseId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-plan-card")));
        Assert.Empty(cut.FindAll(".mp-plan-card.is-acquired"));
        Assert.Empty(cut.FindAll(".mp-acquired-mark"));
        Assert.DoesNotContain("Your membership is active", cut.Markup);
    }

    [Fact]
    public void APurchaseIdPairedWithAnotherPlansRoute_FallsThroughToReady()
    {
        // Ownership alone is not enough. Pairing one's own cheap purchase with an expensive plan's route
        // would render that plan's name and price above an "active" line — a screenshot that reads as a
        // receipt for something nobody bought. Nothing server-side is corrupted, which is exactly why it
        // would go unnoticed; the damage lands on whoever reads the screen at the desk.
        var otherPlansPurchase = Purchase(MembershipPurchaseStatus.Completed, membershipId: Guid.NewGuid());
        var client = new FakePurchaseClient
        {
            PurchaseById = otherPlansPurchase,
            // This client's newest attempt at THIS plan is a different one — so the id in the URL is not it.
            LatestPurchase = null,
        };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: otherPlansPurchase.Id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll(".mp-plan-card.is-acquired"));
        Assert.DoesNotContain("Your membership is active", cut.Markup);
    }

    [Fact]
    public void APurchaseIdThatDoesNotResolve_FallsThroughToReady_WithNoClaimEitherWay()
    {
        // The query is nullable and the three statuses do not cover it: a mistyped id, another tenant's
        // purchase, or a pairing that failed the ownership check all arrive here. Silence is the only honest
        // reading — the page cannot distinguish "no such purchase" from "not yours", and must not try.
        var client = new FakePurchaseClient { PurchaseById = null };

        var (cut, _) = RenderPage(client, SignedInClient(), returnedPurchaseId: Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        Assert.Empty(cut.FindAll(".mp-plan-card.is-acquired"));
    }

    // ── Buying ───────────────────────────────────────────────────────────────

    [Fact]
    public void TappingBuy_OpensThePurchaseAndEntersPayRedirect()
    {
        var client = new FakePurchaseClient();
        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form[action*='liqpay']")));
        Assert.NotNull(client.RequestedPlanId);
        Assert.Equal(PlanId, client.RequestedPlanId);
        // The charge is keyed on the PURCHASE, so the callback resolves to exactly this attempt.
        Assert.Equal($"membership-purchase-{client.LastRequestedPurchaseId}", client.StartedOrderId);
        // D52-X66b (#12216) — an own purchase is not a gift: whether it may pass the online limit is the space's policy's to say.
        Assert.False(client.StartedAsGift);
    }

    // ── «На місці» (#7542) ───────────────────────────────────────────────────

    [Fact]
    public void OnSite_IsNotOffered_WhenTheSpaceTakesOnlyACard()
    {
        var client = new FakePurchaseClient { AcceptsOnSite = false };
        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));

        Assert.Single(cut.FindAll("[role=radio]"));
        Assert.DoesNotContain("On-site", cut.Find(".mp-ways").TextContent);
    }

    [Fact]
    public void OnSite_IsOffered_AsASecondWay_WhenTheSpaceAcceptsIt_AndCardStaysTheDefault()
    {
        var client = new FakePurchaseClient { AcceptsOnSite = true };
        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));

        var ways = cut.FindAll("[role=radio]");
        Assert.Equal(2, ways.Count);
        Assert.Equal("true", ways[0].GetAttribute("aria-checked"));
        Assert.Equal("false", ways[1].GetAttribute("aria-checked"));
        Assert.Contains("On-site", ways[1].TextContent);
    }

    // D52-X66b (#12216) — the space's online-payment limit is used up and the buyer may pay at the desk: the card way is left out, and the
    // purchase goes to the desk with no checkout. The card-only space keeps its card (OnSite_IsNotOffered_WhenTheSpaceTakesOnlyACard).
    [Fact]
    public void AtTheOnlineLimit_OnlyOnSiteIsOffered_AndBuyingGoesToTheDeskWithNoCheckout()
    {
        var client = new FakePurchaseClient { AcceptsOnSite = true, OnlineLimitReached = true };
        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));

        var way = Assert.Single(cut.FindAll("[role=radio]"));
        Assert.Equal("true", way.GetAttribute("aria-checked"));
        Assert.Contains("On-site", way.TextContent);
        Assert.DoesNotContain("Card", cut.Find(".mp-ways").TextContent);

        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-remark")));
        Assert.Equal(PlanId, client.RequestedPlanId);
        Assert.Null(client.StartedOrderId);
        Assert.Contains("host records", cut.Find(".mp-remark").TextContent);
    }

    [Fact]
    public void ChoosingOnSite_OpensThePurchaseWithNoCheckout_AndSaysItWaitsForTheHost()
    {
        var client = new FakePurchaseClient { AcceptsOnSite = true };
        var (cut, _) = RenderPage(client, SignedInClient());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.FindAll("[role=radio]")[1].Click();
        Assert.Equal("true", cut.FindAll("[role=radio]")[1].GetAttribute("aria-checked"));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-remark")));
        Assert.Equal(PlanId, client.RequestedPlanId);
        // Non-vacuity: the card path DOES start a checkout (TappingBuy_OpensThePurchaseAndEntersPayRedirect);
        // this one must not, and must not read as a bought membership either.
        Assert.Null(client.StartedOrderId);
        Assert.Empty(cut.FindAll("form[action*='liqpay']"));
        Assert.Contains("host records", cut.Find(".mp-remark").TextContent);
        Assert.Empty(cut.FindAll(".mp-acquired-mark"));
    }

    [Fact]
    public void TheChargeUsesTheSNAPSHOTSPrice_NotTheLivePlans()
    {
        // The studio may re-price between the tap and the callback, and only one of those numbers is what the
        // client agreed to. The purchase freezes the terms; the checkout must be priced off that freeze.
        var client = new FakePurchaseClient
        {
            Plan = ActivePlan(priceKopecks: 900_000),
            PurchaseToReturn = Purchase(MembershipPurchaseStatus.Requested, priceKopecks: 560_000),
        };

        var (cut, _) = RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotNull(client.StartedAmountKopecks));
        Assert.Equal(560_000, client.StartedAmountKopecks);
    }

    [Fact]
    public void APlanWithdrawnBetweenTheTapAndTheCommand_KeepsThePageOnReadyWithAnInlineError()
    {
        var client = new FakePurchaseClient
        {
            RequestThrows = new InvalidOperationException("membership.plan_not_available"),
        };

        var (cut, _) = RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains("no longer on sale", cut.Find(".mp-error-box").TextContent));
        // Stays on Ready so a retry costs no navigation.
        Assert.NotEmpty(cut.FindAll(".mp-buy"));
        Assert.NotEmpty(cut.FindAll(".mp-offer-head"));
    }

    [Fact]
    public void APlanThatDoesNotResolveAtCommandTime_IsMappedTOO_NotLeftRaw()
    {
        // The commoner of the two refusals and the one easiest to miss: a stale bookmark, a deleted plan or
        // another studio's id all produce plan_not_found, and mapping only plan_not_available leaves this one
        // surfacing raw on the likeliest path.
        var client = new FakePurchaseClient
        {
            RequestThrows = new InvalidOperationException("membership.plan_not_found"),
        };

        var (cut, _) = RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-error-box")));
        var text = cut.Find(".mp-error-box").TextContent;
        Assert.Contains("There is no such membership", text);
        Assert.DoesNotContain("membership.plan_not_found", text);
    }

    // ── Payment refusals: three tiers, two messages ──────────────────────────

    [Theory]
    [InlineData("payment.provider_not_connected")]
    [InlineData("payment.liqpay_public_key_missing")]
    public void AMissingOrIncompleteCredential_ShareOneMessage(string errorKey)
    {
        var client = new FakePurchaseClient { StartThrows = new InvalidOperationException(errorKey) };

        var (cut, _) = RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains("Online payment is unavailable right now", cut.Find(".mp-error-box").TextContent));
    }

    [Fact]
    public void TheTwoCredentialTiersRenderTheSAMEString_AndTheDemoTenantRendersADifferentOne()
    {
        // The assertion the theory above cannot make on its own: that the first two SHARE their copy while
        // the third does not. To a client a missing credential and an incomplete one are the same event; a
        // demo tenant is not, because "try again later" would invite a wait for something that will never
        // happen.
        var notConnected = MessageFor("payment.provider_not_connected");
        var keyMissing = MessageFor("payment.liqpay_public_key_missing");
        var demo = MessageFor(DomainErrorCodes.Payment.LiqPayDemoCredential);

        Assert.Equal(notConnected, keyMissing);
        Assert.NotEqual(notConnected, demo);
        Assert.Contains("demonstration", demo);
    }

    private static string MessageFor(string errorKey)
    {
        using var ctx = new MembershipPurchasePageTests();
        var client = new FakePurchaseClient { StartThrows = new InvalidOperationException(errorKey) };
        var (cut, _) = ctx.RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-error-box")));
        return cut.Find(".mp-error-box").TextContent.Trim();
    }

    // ── Loading + double-submit ──────────────────────────────────────────────

    [Fact]
    public void TheLoadingStateIsARealSkeleton_SizedToTheCardItReplaces()
    {
        // A gate so the page cannot regress to the booking route's plain "Loading…" text, which that page's
        // own spec flags as a facet-wide gap. Held in the loading state by a context read that never returns.
        var client = new FakePurchaseClient { HangOnContext = true };
        Services.AddScoped<IMembershipPurchaseClient>(_ => client);
        Services.AddScoped<FlowOS.Web.Errors.IErrorPageIdentityClient>(_ => new FakeIdentity("Anna K", "••• 12 45"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(ps => ps
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(SignedInClient())))
            .AddChildContent<MembershipPurchasePage>(cps => cps
                .Add(p => p.Slug, Slug)
                .Add(p => p.PlanId, PlanId)));

        var page = cut.FindComponent<MembershipPurchasePage>();
        Assert.NotEmpty(page.FindAll(".mp-skeleton"));
        Assert.NotEmpty(page.FindAll(".mp-sk-price"));
    }

    [Fact]
    public void TheKeyDisablesAndRelabelsWhileSubmitting_SoASecondTapCannotRaiseASecondPurchase()
    {
        // A second purchase is a second order and a second charge.
        var gate = new TaskCompletionSource();
        var client = new FakePurchaseClient { RequestGate = gate.Task };

        var (cut, _) = RenderPage(client, SignedInClient());
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-buy")));
        cut.Find(".mp-buy").Click();

        cut.WaitForAssertion(() => Assert.True(cut.Find(".mp-buy").HasAttribute("disabled")));
        Assert.Contains("Processing", cut.Find(".mp-buy").TextContent);

        gate.SetResult();
    }

    /// <summary>
    /// One fake for the page's single collaborator — which is the payoff of routing every read and write
    /// through <see cref="IMembershipPurchaseClient"/>: the states below are reached by SETTING DATA, not by
    /// assembling seven handlers over ten substituted repositories.
    /// </summary>
    private sealed class FakeIdentity(string displayName, string? phoneMask) : FlowOS.Web.Errors.IErrorPageIdentityClient
    {
        public Task<FlowOS.Web.Errors.SignedInIdentity?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult<FlowOS.Web.Errors.SignedInIdentity?>(new(displayName, phoneMask));
    }

    private sealed class FakePurchaseClient : IMembershipPurchaseClient
    {
        public MembershipPlanDto? Plan { get; set; } = ActivePlan();
        public StorefrontPurchaseContext? Context { get; set; } = Sentinel;
        public bool PlanBelongsToAnotherTenant { get; set; }
        public bool IsBookingOpen { get; set; } = true;
        public DateTimeOffset? BookingOpensAtUtc { get; set; }
        public bool HangOnContext { get; set; }
        public bool AcceptsOnSite { get; set; }
        public bool OnlineLimitReached { get; set; }
        public bool? StartedAsGift { get; private set; }

        public MembershipDto? UsableMembership { get; set; }
        public bool ThrowOnUsableMembership { get; set; }
        public MembershipDto? AcquiredMembership { get; set; }

        public MembershipPurchaseDto? LatestPurchase { get; set; }
        // #14120 — a gift begun beside their own purchase; LatestPurchase alone answers for whichever kind it is.
        public MembershipPurchaseDto? LatestGift { get; set; }
        public MembershipPurchaseDto? PurchaseById { get; set; }
        public MembershipPurchaseDto? PurchaseToReturn { get; set; }

        public LiqPayCheckoutResult? ResumeResult { get; set; }
        public string? ResumedMonobankPage { get; set; }
        public Exception? ResumeThrows { get; set; }
        public Exception? RequestThrows { get; set; }
        public Exception? StartThrows { get; set; }
        public Task? RequestGate { get; set; }

        public string? ResumedOrderId { get; private set; }
        public string? StartedOrderId { get; private set; }
        public long? StartedAmountKopecks { get; private set; }
        public Guid? RequestedPlanId { get; private set; }
        public Guid? LastRequestedPurchaseId { get; private set; }

        // A marker meaning "build the context from the properties above". Distinguishing it from an explicit
        // null is what lets a test say Context = null to mean "this slug resolves to nothing".
        private static readonly StorefrontPurchaseContext Sentinel =
            new(default, "sentinel", null, true, null);

        public async Task<StorefrontPurchaseContext?> GetPurchaseContextAsync(
            string tenantSlug, Guid planId, PlatformActorId? viewer, CancellationToken cancellationToken)
        {
            if (HangOnContext)
                await new TaskCompletionSource().Task;

            if (!ReferenceEquals(Context, Sentinel))
                return Context;

            return new StorefrontPurchaseContext(
                Tenant, "My Studio", PlanBelongsToAnotherTenant ? null : Plan, IsBookingOpen, BookingOpensAtUtc, AcceptsOnSite, OnlineLimitReached);
        }

        public bool HasExistingClient { get; set; } = true;
        public int ClientsResolved { get; private set; }

        public Task<Guid?> FindClientIdAsync(
            TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<Guid?>(HasExistingClient ? ClientId : null);

        public Task<Guid> ResolveClientIdAsync(
            TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
        {
            ClientsResolved++;
            return Task.FromResult(ClientId);
        }

        public Task<MembershipDto?> GetUsableMembershipAsync(
            TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => ThrowOnUsableMembership
                ? throw new InvalidOperationException("memberships.unavailable")
                : Task.FromResult(UsableMembership);

        public Task<MembershipDto?> GetActiveMembershipAsync(
            TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
            => Task.FromResult(AcquiredMembership);

        public Task<MembershipPurchaseDto?> GetLatestPurchaseForPlanAsync(
            TenantId tenantId, Guid clientId, Guid planId, bool gift, CancellationToken cancellationToken)
            => Task.FromResult(new[] { LatestPurchase, LatestGift }.FirstOrDefault(p => p is not null && (p.Gift is not null) == gift));

        public Task<MembershipPurchaseDto?> GetPurchaseStateAsync(
            TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
            => Task.FromResult(PurchaseById);

        public async Task<MembershipPurchaseDto> RequestPurchaseAsync(
            TenantId tenantId, Guid clientId, Guid planId, CancellationToken cancellationToken)
        {
            if (RequestGate is not null)
                await RequestGate;

            if (RequestThrows is not null)
                throw RequestThrows;

            RequestedPlanId = planId;
            var purchase = PurchaseToReturn ?? Purchase(MembershipPurchaseStatus.Requested);
            LastRequestedPurchaseId = purchase.Id;
            return purchase;
        }

        public MembershipGiftIntent? RequestedGift { get; private set; }
        public BuyerGiftPurchase? GiftView { get; set; }
        public (Guid PurchaseId, PlatformActorId Buyer)? GiftViewAskedFor { get; private set; }
        public string? StartedDescription { get; private set; }

        public Task<MembershipPurchaseDto> RequestGiftPurchaseAsync(
            TenantId tenantId, Guid clientId, Guid planId, MembershipGiftIntent gift, CancellationToken cancellationToken)
        {
            if (RequestThrows is not null)
                throw RequestThrows;

            RequestedPlanId = planId;
            RequestedGift = gift;
            var purchase = PurchaseToReturn ?? Purchase(MembershipPurchaseStatus.Requested) with
            {
                Gift = new MembershipPurchaseGiftDto(gift.RecipientName, gift.Wish, 6),
            };
            LastRequestedPurchaseId = purchase.Id;
            return Task.FromResult(purchase);
        }

        public Task<BuyerGiftPurchase?> GetBuyerGiftPurchaseAsync(
            TenantId tenantId, Guid purchaseId, Guid planId, PlatformActorId buyer, CancellationToken cancellationToken)
        {
            GiftViewAskedFor = (purchaseId, buyer);
            return Task.FromResult(GiftView?.Purchase.Id == purchaseId ? GiftView : null);
        }

        public Task<OnlineCheckoutResult?> ResumeCheckoutAsync(
            TenantId tenantId, string orderId, string callbackUrl, string returnUrl, CancellationToken cancellationToken)
        {
            if (ResumeThrows is not null)
                throw ResumeThrows;

            ResumedOrderId = orderId;
            return Task.FromResult(ResumedMonobankPage is { } page
                ? new OnlineCheckoutResult(PaymentProvider.Monobank, Guid.NewGuid(), LiqPayData: null, LiqPaySignature: null, page)
                : ResumeResult is null ? null : OnlineCheckoutResult.FromLiqPay(ResumeResult));
        }

        public Task<OnlineCheckoutResult> StartCheckoutAsync(
            TenantId tenantId, PlatformActorId payer, string orderId, long amountKopecks, string description,
            string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken, bool isGift = false)
        {
            if (StartThrows is not null)
                throw StartThrows;

            StartedAsGift = isGift;
            StartedOrderId = orderId;
            StartedAmountKopecks = amountKopecks;
            StartedDescription = description;
            return Task.FromResult(OnlineCheckoutResult.FromLiqPay(new LiqPayCheckoutResult("data", "signature", Guid.NewGuid())));
        }
    }
}

// #6252 — records what the page logged, so the refusal tests above can assert on a real log line. Mirrors
// BookingPageTests.cs's own copy (file-scoped, so not shared across test files).
file sealed class CapturingLoggerProvider : ILoggerProvider
{
    public List<(LogLevel Level, string Message)> Records { get; } = [];

    public ILogger CreateLogger(string categoryName) => new Recorder(Records);

    public void Dispose() { }

    private sealed class Recorder(List<(LogLevel, string)> records) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => records.Add((logLevel, formatter(state, exception)));
    }
}
