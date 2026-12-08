using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using NSubstitute;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Pages.Admin.Settings.Billing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #4477/#4531 (DEC-093) — the one-tier, by-period purchase surface. Guards: a subject who does NOT hold Pro
// sees the three purchasable period cards and NOT the "already subscribed" notice; one who DOES (Trialing
// in-window / Active / PastDue) sees the reverse — nothing to purchase, no duplicate subscription can be
// started from here. #5364 — "does not hold Pro" covers both the Free subject and the LAPSED one
// (Suspended/Cancelled/trial-expired); this file asserted the opposite for the lapsed half until then, and
// passed, because the page agreed with it. A successful purchase start renders the real LiqPay form (data+signature), never a
// client-side "you are now Pro" — this page stays server-authoritative throughout (billing-subscription-ux.md:39).
public sealed class PlanComparisonPageTests : FlowOSTestContext
{
    private readonly FakePurchaseClient _client = new();
    private readonly TenantId _tenantId = new(Guid.NewGuid());

    public PlanComparisonPageTests()
    {
        Services.AddSingleton<ISubscriptionBillingClient>(_client);
        _rent.GetQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new RentableHallQuotaDto(1, 1));
        _online.GetAsync(Arg.Any<TenantId?>(), Arg.Any<PlatformActorId?>(), Arg.Any<IReadOnlyCollection<DateTimeOffset>>(), Arg.Any<OnlineWeekSeries?>(), Arg.Any<CancellationToken>())
            .Returns(new OnlineWeekQuota(1, true, new DateOnly(2026, 11, 16), 0));
        Services.AddSingleton(_rent);
        Services.AddSingleton(_online);
    }

    private readonly IRentalTermsClient _rent = Substitute.For<IRentalTermsClient>();
    private readonly IOnlineWeekQuotaClient _online = Substitute.For<IOnlineWeekQuotaClient>();

    // Board Tariff (#10589): a free space sees its week's limits, the numbers read from the guards' own handlers; a Pro one sees no limits.
    [Fact]
    public void Free_ShowsTheWeeksLimits_AsUsedOfCap_AndTheRowsWithPro()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["0 of 1", "1 of 1"], cut.FindAll(".pc-use-num").Select(n => n.TextContent.Trim()).ToArray());
            Assert.Single(cut.FindAll(".pc-use-num.pc-use-full"));
            Assert.Equal(2, cut.FindAll(".pc-row").Count);
            Assert.Equal("Free", cut.Find(".pc-state-name").TextContent.Trim());
        });
    }

    // D52-X66a / X66b (#12216, layer 2d) — with Release.Platform.ProLimits on, a free space also sees the month's online payments: amber from 80 %,
    // the sentence about what follows the limit, and the third «З Pro» row. The reading is null with the flag off, so the section never draws.
    [Fact]
    public void TheFlagOn_Free_ShowsTheMonthsOnlinePayments_AmberFromEighty()
    {
        UseLimits(new OnlinePaymentQuotaReading(20, 16, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 1)));
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var payments = cut.Find("[data-testid=plans-online-payments]");
            Assert.Equal("16 of 20", payments.QuerySelector(".pc-use-num")!.TextContent.Trim());
            Assert.NotNull(payments.QuerySelector(".pc-use-num.pc-use-near"));
            Assert.Contains("After 20 — only pay on site until 1 January", payments.TextContent);
            Assert.Contains("December", cut.Find(".pc-sec").TextContent);
            Assert.Equal("Online payments, online classes, halls, products, sites", cut.Find("[data-testid=plans-with-pro] .pc-row-name").TextContent.Trim());
            Assert.Single(cut.FindAll(".pc-row"));
        });
    }

    // Board Tariff «Зараз» (D52-X66d): the held halls, shop products and widget sites against their limits, for a space and never for a teacher.
    [Fact]
    public void TheFlagOn_Free_ShowsWhatIsHeldNow_ShopAndWidgetBesideHalls()
    {
        UseLimits(new OnlinePaymentQuotaReading(20, 16, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 1)));
        var shop = Substitute.For<FlowOS.Web.Shop.IShopAdminClient>();
        shop.GetProductQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new FlowOS.Modules.Shop.Application.Quotas.ShopProductQuotaReading(3, 2));
        Services.AddScoped(_ => shop);
        var widget = Substitute.For<FlowOS.Web.Booking.IBookingWidgetSettingsClient>();
        widget.GetAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(new FlowOS.Web.Booking.BookingWidgetSettingsView(
            true, "s", new FlowOS.Modules.Booking.Application.Queries.BookingWidgetSettingsDto([], "#495e30", FlowOS.Modules.Booking.Domain.ValueObjects.WidgetColour.LightInk, FlowOS.Modules.Booking.Domain.ValueObjects.WidgetFirstStep.Discipline),
            new FlowOS.Modules.Booking.Application.Quotas.WidgetSiteQuotaReading(1, 1)));
        Services.AddScoped(_ => widget);
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("1 of 1", cut.Find("[data-testid=plans-halls] .pc-use-num").TextContent.Trim());
            Assert.Equal("2 of 3", cut.Find("[data-testid=plans-shop] .pc-use-num").TextContent.Trim());
            Assert.Equal("1 of 1", cut.Find("[data-testid=plans-widget] .pc-use-num").TextContent.Trim());
            Assert.Contains("pc-use-full", cut.Find("[data-testid=plans-widget] .pc-use-num").ClassName);
            Assert.DoesNotContain("pc-use-full", cut.Find("[data-testid=plans-shop] .pc-use-num").ClassName);
        });
    }

    [Fact]
    public void TheFlagOn_AtTheLimit_TheCounterIsInTheRoseKey_NotAmber()
    {
        UseLimits(new OnlinePaymentQuotaReading(20, 20, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 1)));
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var payments = cut.Find("[data-testid=plans-online-payments]");
            Assert.NotNull(payments.QuerySelector(".pc-use-num.pc-use-full"));
            Assert.Null(payments.QuerySelector(".pc-use-near"));
        });
    }

    // The flag off: nothing of the month, and no trial key — «Активувати Pro» stays alone, as before.
    [Fact]
    public void TheFlagOff_ShowsNoMonthSection_AndOnlyTheActivateKey()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pc-use")));
        Assert.Empty(cut.FindAll("[data-testid=plans-online-payments]"));
        Assert.Equal(["Activate Pro"], DockLabels());
    }

    // D52-X66b (1) — «Спробувати Pro» is the only place a trial starts: offered to a subject that never had a subscription, before «Активувати Pro».
    [Fact]
    public async Task TheFlagOn_ANeverSubscribedSubject_IsOfferedTryPro_AndStartingItReadsTheTrialBack()
    {
        UseLimits(new OnlinePaymentQuotaReading(20, 3, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 1)));
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.OnTrial = () => _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, new DateTimeOffset(2099, 12, 19, 12, 0, 0, TimeSpan.Zero), null, null, null, null, false, true);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(["Try Pro", "Activate Pro"], DockLabels()));

        await cut.InvokeAsync(() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!.First().OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Equal("Pro", cut.Find(".pc-state-name").TextContent.Trim()));
        Assert.Equal(_tenantId, _client.TrialTenant);
        Assert.Empty(cut.FindAll(".pc-use"));
    }

    [Fact]
    public async Task TheFlagOn_ARefusedTrial_ShowsTheReason_AndTheSubjectStaysFree()
    {
        UseLimits(new OnlinePaymentQuotaReading(20, 3, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 1)));
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.TrialError = FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Subscription.TrialUnavailable;
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, DockLabels().Length));

        await cut.InvokeAsync(() => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!.First().OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.Contains("trial is not available", cut.Find("[data-testid=trial-error]").TextContent));
        Assert.Equal("Free", cut.Find(".pc-state-name").TextContent.Trim());
    }

    // A lapsed subject (a trial that ran out) has a subscription row: the trial is never re-granted, so the key is not offered.
    [Fact]
    public void TheFlagOn_ALapsedSubject_IsNotOfferedTryPro()
    {
        UseLimits(new OnlinePaymentQuotaReading(20, 3, new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateOnly(2027, 1, 1)));
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Cancelled, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pc-use")));
        Assert.Equal(["Activate Pro"], DockLabels());
    }

    private void UseLimits(OnlinePaymentQuotaReading reading)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformProLimits));
        var payments = Substitute.For<FlowOS.Web.Payments.IPaymentProviderConnectionsClient>();
        payments.GetOnlinePaymentQuotaAsync(Arg.Any<FlowOS.Web.Payments.PaymentsSubject>(), Arg.Any<CancellationToken>()).Returns(reading);
        Services.AddScoped(_ => payments);
    }

    private string[] DockLabels()
        => Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current?.Keys?.Select(k => k.Label).ToArray() ?? [];

    [Fact]
    public void Pro_ShowsNoWeekLimits()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Active, null, new DateTimeOffset(2027, 1, 5, 0, 0, 0, TimeSpan.Zero), null, null, null, false, true);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Pro", cut.Find(".pc-state-name").TextContent.Trim()));
        Assert.Empty(cut.FindAll(".pc-use"));
        _rent.DidNotReceive().GetQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    // #11972 (board TariffTrialBuy, owner choice 02.12) — a running no-card trial holds Pro and may still buy: the periods are
    // offered, with the note that the paid period starts at the trial's end, and the state says it is a trial.
    [Fact]
    public void ANoCardTrial_IsOfferedThePeriods_WithThePaidPeriodStartingAtTheTrialEnd()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, new DateTimeOffset(2099, 12, 8, 12, 0, 0, TimeSpan.Zero), null, null, null, null, false, true,
            CanBuyDuringTrial: true);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Monthly", visible);
            Assert.Contains("Yearly", visible);
            Assert.DoesNotContain("already have a subscription", visible);
            Assert.Contains("starts on 8 December", cut.Find("[data-testid=trial-buy-note]").TextContent);
            Assert.Equal("trial · until 8 December", cut.Find(".pc-state-note").TextContent.Trim());
        });
    }

    // A trial that already has a card (or anything else holding Pro that may not buy) keeps the notice, not the periods.
    [Fact]
    public void ATrialThatMayNotBuy_KeepsTheAlreadySubscribedNotice()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, new DateTimeOffset(2099, 12, 8, 12, 0, 0, TimeSpan.Zero), null, null, "Visa", "50", false, true,
            CanBuyDuringTrial: false);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("already have a subscription", string.Concat(cut.Nodes.Select(n => n.TextContent))));
        Assert.Empty(cut.FindAll("#pc-plans"));
        Assert.Empty(cut.FindAll("[data-testid=trial-buy-note]"));
    }

    // #11972 (board TariffExtendBuy, owner 02.12) — a live paid Pro is offered the periods to extend, each keyed «Extend», with the note
    // that the period starts where the current one ends.
    [Fact]
    public void ALivePaidPro_IsOfferedThePeriodsToExtend_FromItsCurrentEnd()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null, new DateTimeOffset(2099, 1, 15, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true,
            CanExtend: true);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Yearly", visible);
            Assert.DoesNotContain("already have a subscription", visible);
            Assert.Contains("starts on 15 January", cut.Find("[data-testid=extend-note]").TextContent);
            Assert.All(cut.FindAll("#pc-plans button"), b => Assert.Equal("Extend", b.TextContent.Trim()));
            // Board TariffExtendBuy: the state reads «до 15 січня», a day and a month, as on the trial — not «15.01.2099» (staging walk, 02.12).
            Assert.Equal("until 15 January", cut.Find(".pc-state-note").TextContent.Trim());
            Assert.Empty(cut.FindAll("[data-testid=trial-buy-note]"));
        });
    }

    [Fact]
    public void Free_Shows_AllThreePurchasablePeriods_AndNoAlreadySubscribedNotice()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Monthly", visible);
            Assert.Contains("6 months", visible);
            Assert.Contains("Yearly", visible);
            Assert.DoesNotContain("already have a subscription", visible);

            // Displayed prices must read from SubscriptionPlanPricing.PriceFor — the same source
            // StartSubscriptionPurchaseHandler charges — never a literal that could drift from it (#4531).
            // This page always purchases for a tenant (Studio subject), so it's the Studio rate (#4537).
            Assert.Contains("1 500 UAH", visible);
            Assert.Contains("8 100 UAH", visible);
            Assert.Contains("15 000 UAH", visible);

            // #5366 — the "full comparison coming soon" notice belongs here, beside the purchase cards
            // it is actually about; the sibling test on AnyNonFreeState pins that it does NOT show
            // where there is nothing to purchase.
            Assert.Contains("coming soon", visible, StringComparison.OrdinalIgnoreCase);
        });
    }

    // #4890 — the acceptance line. The version numbers matter as much as the links: the record the purchase
    // writes names an EDITION, so a line that omitted it would leave the buyer agreeing to "the offer"
    // while the row says "offer ed. 3" — evidence and disclosure describing different things.
    [Fact]
    public void Free_NamesTheEditionsBeingAccepted_AndLinksToBothInstruments()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.Terms =
        [
            new(AcceptedLegalDocumentKind.PublicOffer, 3),
            new(AcceptedLegalDocumentKind.RefundPolicy, 1),
        ];

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var line = cut.Find(".pc-plans-acceptance");
            // The separator is asserted, not just the words: without it the prefix and the first link ran
            // together as "you accept:Public offer" — Razor emits no whitespace between an expression and
            // the loop that follows it, and a plain leading space would be collapsed by HTML.
            Assert.Contains("By subscribing you accept:\u00A0Public offer", line.TextContent);
            Assert.Contains("Public offer", line.TextContent);
            Assert.Contains("ed. 3", line.TextContent);
            Assert.Contains("Refund policy", line.TextContent);
            Assert.Contains("ed. 1", line.TextContent);

            var hrefs = line.QuerySelectorAll("a").Select(a => a.GetAttribute("href") ?? string.Empty).ToArray();
            Assert.Equal<string>(["/offer", "/refund-policy"], hrefs);
        });
    }

    // Nothing published → the purchase is WITHDRAWN, not merely undisclosed. An earlier revision of this
    // page hid the line and left the cards: a working Buy button beside no statement of what is being
    // agreed to, whose click would then record an acceptance the buyer never saw.
    [Fact]
    public void Free_WithNothingPublished_WithdrawsThePurchase_NotJustTheLine()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.Terms = [];

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Empty(cut.FindAll(".pc-plans-acceptance"));
            Assert.Empty(cut.FindAll(".pc-plan"));
            Assert.DoesNotContain("1 500 UAH", visible);
            // The positive half, in the same run: the page rendered its refusal, so the three absences
            // above are a withdrawn purchase and not a page that never loaded.
            Assert.Contains("temporarily unavailable", visible);
        });
    }

    // The case an empty-list test does NOT cover, and the one that actually happened: ONE required
    // instrument published and the other not. The page used to read that as "terms known" — three live
    // CTAs above a line naming the offer alone — because it checked non-emptiness instead of the required
    // set. Found on the dev stand by unpublishing the refund policy, not by this suite.
    [Fact]
    public void Free_WithOnlyOneRequiredInstrumentPublished_WithdrawsThePurchase()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.Terms = [new(AcceptedLegalDocumentKind.PublicOffer, 3)];

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Empty(cut.FindAll(".pc-plan"));
            Assert.Empty(cut.FindAll(".pc-plans-acceptance"));
            Assert.Contains("temporarily unavailable", visible);
        });
    }

    // A failed READ is not the same fact as "nothing is published", but it has the same consequence: we
    // cannot state what is being accepted, so we must not take money. Before this, a transient error left
    // the cards live and the line gone.
    [Fact]
    public void Free_WhenTheTermsReadThrows_AlsoWithdrawsThePurchase()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.TermsThrow = new InvalidOperationException("contenthub unreachable");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".pc-plan"));
            Assert.Contains("temporarily unavailable", string.Concat(cut.Nodes.Select(n => n.TextContent)));
        });
    }

    // The handler can only refuse a stale disclosure if the page tells it what it displayed. This asserts
    // the two are the same list rather than two independent reads that happen to agree today.
    [Fact]
    public async Task Purchase_CarriesTheEditionsItDisplayed_IntoTheCommand()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.PurchaseResult = SubscriptionPurchaseResult.Ok(HostedCheckout.FormPost(
            "https://acquirer.example/checkout",
            new Dictionary<string, string> { ["data"] = "data", ["signature"] = "sig" }));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".pc-plan button")));
        await cut.Find(".pc-plan button").ClickAsync(new Microsoft.AspNetCore.Components.Web.MouseEventArgs());

        cut.WaitForAssertion(() =>
        {
            Assert.NotNull(_client.LastTermsShown);
            Assert.Equal(_client.Terms, _client.LastTermsShown);
        });
    }

    // #5366 — the feature list named Shop (removed from Pro's offer by #4894) and omitted online
    // payments (the gate that actually routes a visitor to this page, #4337), diverging from /pricing's
    // Pro set in both directions. Pins the corrected, matching set — same two capabilities (online payments, online classes; Achievements left, #6960), online
    // payments first — so a future edit that reintroduces the mismatch fails here rather than being
    // found by a third reader (spec §Pro capability list).
    [Fact]
    public void ListsTheShippedProCapabilities_OnlinePaymentsFirst_NeverShop()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var names = cut.FindAll(".pc-feature-name").Select(n => n.TextContent).ToArray();
            Assert.Equal(["Online payments", "Online classes"], names);
            Assert.DoesNotContain("Shop", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("Achievements", cut.Markup, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Free_ShowsRecurringChargeDisclosure_BeforeThePurchaseCta()
    {
        // #4506 — recurringbytoken is unconditional for this purchase path, so the disclosure must
        // always be visible next to the CTA, not only after a purchase is started.
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("save your card", visible);
            Assert.Contains("Renews automatically", visible);
        });
    }

    // #5364 — the states where Pro is LIVE. Only these have nothing to sell.
    [Theory]
    [InlineData(SubscriptionViewState.Trialing)]
    [InlineData(SubscriptionViewState.Active)]
    [InlineData(SubscriptionViewState.PastDue)]
    public void WhileProIsLive_ShowsAlreadySubscribed_NotThePurchaseCards(SubscriptionViewState state)
    {
        _client.View = new SubscriptionBillingView(state, null, null, null, null, null, false, true);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("already have a subscription", visible);
            Assert.DoesNotContain("pc-plans", cut.Markup);
            // #5366 — the "full comparison coming soon" notice used to render unconditionally, so it
            // used to show even to someone offered nothing to buy at all. It is now scoped to the
            // purchasable branch and must not appear here.
            Assert.DoesNotContain("coming soon", visible, StringComparison.OrdinalIgnoreCase);
        });
    }

    // #5364 — the states where a row EXISTS but grants nothing. This test is the one that was inverted:
    // its predecessor asserted these two states show "already have a subscription", and it passed, because
    // the page really did say that. A subject in either had no way to buy Pro on any surface — the page said
    // they already had it, «Підписка» offered no action, and StartSubscriptionPurchaseHandler refused with
    // already_exists. A green test is not evidence until it has been seen to fail for the right reason:
    // revert PlanComparisonPage's `_holdsPro` to `_currentState != Free` and this test must go red.
    [Theory]
    [InlineData(SubscriptionViewState.Suspended)]
    [InlineData(SubscriptionViewState.Cancelled)]
    public void WhenTheSubscriptionHasLapsed_ShowsThePurchaseCards_NotAlreadySubscribed(SubscriptionViewState state)
    {
        _client.View = new SubscriptionBillingView(state, null, null, null, null, null, false, false);

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.DoesNotContain("already have a subscription", visible);
            Assert.Contains("pc-plans", cut.Markup);
        });
    }

    // The read failed, so the entitlement is unknown. The purchase stays reachable: the handler refuses a
    // genuine double-purchase on its own, whereas a false "already subscribed" is unrecoverable from the UI.
    [Fact]
    public void WhenTheSubscriptionReadFails_ShowsThePurchaseCards_RatherThanAFalseAlreadySubscribed()
    {
        _client.Throw = true;

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("already have a subscription", string.Concat(cut.Nodes.Select(n => n.TextContent)));
            Assert.Contains("pc-plans", cut.Markup);
        });
    }

    // The form-POST shape (LiqPay's): the page posts the fields it is handed, to the URL it is handed.
    [Fact]
    public void BuyingMonthly_PostsTheAcquirersFieldsToTheAddressItWasHanded_NeverInfersActivationLocally()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.PurchaseResult = SubscriptionPurchaseResult.Ok(HostedCheckout.FormPost(
            "https://acquirer.example/checkout",
            new Dictionary<string, string> { ["data"] = "the-data", ["signature"] = "the-sig" }));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("Monthly", string.Concat(cut.Nodes.Select(n => n.TextContent))));

        var buyButtons = cut.FindAll("button.flow-btn-publish");
        Assert.NotEmpty(buyButtons);
        buyButtons[0].Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(BillingPeriod.Month, _client.LastPeriod);
            Assert.Equal(_tenantId, _client.LastTenant);
            Assert.NotEmpty(cut.FindAll("form[action='https://acquirer.example/checkout']"));
            Assert.Contains("the-data", cut.Markup);
            Assert.Contains("the-sig", cut.Markup);
            // Server-authoritative: the page never shows a locally-inferred "you are Pro now" message.
            Assert.DoesNotContain("Pro active", string.Concat(cut.Nodes.Select(n => n.TextContent)));
        });
    }

    // The redirect shape (Monobank's): an acquirer that mints one invoice page per purchase and answers with
    // its address. #5162 — the page rendered a form to a HARD-CODED liqpay.ua action, so this purchase would
    // have sent the buyer to LiqPay on a stand configured for someone else, and nothing would have said so.
    [Fact]
    public void BuyingMonthly_FollowsTheAcquirersMintedPage_WhenTheHandoffIsARedirect()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.PurchaseResult = SubscriptionPurchaseResult.Ok(
            HostedCheckout.Redirect("https://pay.acquirer.example/invoice/xyz"));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("Monthly", string.Concat(cut.Nodes.Select(n => n.TextContent))));

        cut.FindAll("button.flow-btn-publish")[0].Click();

        cut.WaitForAssertion(() =>
        {
            var link = cut.Find("a.flow-btn-publish[href='https://pay.acquirer.example/invoice/xyz']");
            Assert.Equal("_blank", link.GetAttribute("target"));
            Assert.Empty(cut.FindAll("form"));
        });
    }

    // The control for both of the above, and the whole point of #5162: no acquirer's address survives in
    // this page's own markup. A green pair of shape tests would still pass if the hard-coded form were
    // left behind beside them.
    [Fact]
    public void ThePage_NeverNamesAnAcquirersAddressItself()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.PurchaseResult = SubscriptionPurchaseResult.Ok(
            HostedCheckout.Redirect("https://pay.acquirer.example/invoice/xyz"));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("Monthly", string.Concat(cut.Nodes.Select(n => n.TextContent))));

        cut.FindAll("button.flow-btn-publish")[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("pay.acquirer.example", cut.Markup));
        Assert.DoesNotContain("liqpay.ua", cut.Markup);
        Assert.DoesNotContain("monobank.ua", cut.Markup);
    }

    [Fact]
    public void AFailedPurchaseStart_ShowsTheLocalizedError_NeverTheRawCode()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.PurchaseResult = SubscriptionPurchaseResult.Fail("platform.subscription.already_exists");

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("Monthly", string.Concat(cut.Nodes.Select(n => n.TextContent))));

        cut.FindAll("button.flow-btn-publish")[0].Click();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.DoesNotContain("platform.subscription.already_exists", visible);
            Assert.Contains("Subscription", visible); // the localized sentence names it in prose
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("tenant_id", _tenantId.Value.ToString()),
            // A signed-in person is always named; the purchase carries who buys (DEC-429).
            new Claim("platform_actor_id", _actorId.Value.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PlanComparisonPage>());
    }

    // #11976 — the teacher's page: her own subscription, signed in with no tenant at all.
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderTeacherPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("platform_actor_id", _actorId.Value.ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FlowOS.Web.Components.Pages.Practitioner.PractitionerPlansPage>());
    }

    private readonly FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId _actorId = new(Guid.NewGuid());

    // #11976 — a free teacher is offered the three periods at the PRACTITIONER prices (500 / 2 700 / 5 000), the rate her purchase is
    // charged at, never the space's; her week shows the online classes alone, read for her as a person.
    [Fact]
    public void ATeacher_IsOfferedThePeriods_AtThePractitionerPrices_WithTheOnlineLimitAlone()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderTeacherPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["500 UAH", "2 700 UAH", "5 000 UAH"], cut.FindAll(".pc-plan-price").Select(n => n.TextContent.Trim()).ToArray());
            Assert.Equal(["0 of 1"], cut.FindAll(".pc-use-num").Select(n => n.TextContent.Trim()).ToArray());
            Assert.Single(cut.FindAll(".pc-row"));
        });
        Assert.False(_client.TenantRead);
        _rent.DidNotReceive().GetQuotaAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
        _online.Received().GetAsync(null, _actorId, Arg.Any<IReadOnlyCollection<DateTimeOffset>>(), null, Arg.Any<CancellationToken>());
    }

    // #11976 — the purchase is started for HER (the practitioner subject), and the acquirer returns her to her own plans page.
    [Fact]
    public void ATeacher_BuyingAPeriod_StartsThePractitionerPurchase_ReturningToHerPlansPage()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        _client.PurchaseResult = SubscriptionPurchaseResult.Ok(HostedCheckout.Redirect("https://pay.example/inv/1"));

        var cut = RenderTeacherPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("#pc-plans button").Count));

        cut.FindAll("#pc-plans button")[2].Click();

        cut.WaitForAssertion(() => Assert.Equal(_actorId, _client.LastActor));
        Assert.Equal(BillingPeriod.Year, _client.LastPeriod);
        Assert.Null(_client.LastTenant);
        Assert.EndsWith("/practitioner/settings/billing/plans", _client.LastResultUrl);
        Assert.Equal(_client.Terms, _client.LastTermsShown);
    }

    // #11976 — a direct hit with no person on the session is refused, not shown as a free plan to buy.
    [Fact]
    public void TheTeacherPage_WithNoActorClaim_IsAccessUnavailable()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity([], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(anonymous)))
            .AddChildContent<FlowOS.Web.Components.Pages.Practitioner.PractitionerPlansPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll("#pc-plans"));
    }

    private sealed class FakePurchaseClient : ISubscriptionBillingClient
    {
        public SubscriptionBillingView View { get; set; } = new(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        public SubscriptionPurchaseResult PurchaseResult { get; set; } = SubscriptionPurchaseResult.Fail("unset");

        // #5364 — the subscription read itself fails, which the page catches and logs.
        public bool Throw { get; set; }

        // #4890 — the editions the acceptance line names. Defaults to both instruments in force, which is
        // the ordinary state; a test that wants the "nothing published" surface sets it empty.
        public IReadOnlyList<AcceptedTermsEdition> Terms { get; set; } =
        [
            new(AcceptedLegalDocumentKind.PublicOffer, 3),
            new(AcceptedLegalDocumentKind.RefundPolicy, 1),
        ];
        public BillingPeriod? LastPeriod { get; private set; }
        public TenantId? LastTenant { get; private set; }
        public FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? LastActor { get; private set; }
        public string? LastResultUrl { get; private set; }
        public bool TenantRead { get; private set; }

        // D52-X66b (1) — the trial start: null answers a granted trial (and runs OnTrial to flip the view), a code answers a refusal.
        public string? TrialError { get; set; }
        public Action? OnTrial { get; set; }
        public TenantId? TrialTenant { get; private set; }

        public Task<string?> StartTrialForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            TrialTenant = tenant;
            if (TrialError is null)
                OnTrial?.Invoke();
            return Task.FromResult(TrialError);
        }

        public Task<SubscriptionBillingView> GetForPractitionerAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(View);

        public Task<SubscriptionBillingView> GetForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
            => (TenantRead = true) && Throw
                ? Task.FromException<SubscriptionBillingView>(new InvalidOperationException("read failed"))
                : Task.FromResult(View);

        // Captured so a test can prove the page carried the editions it DISPLAYED into the purchase —
        // the whole point of the handler's staleness check is that these two are the same list.
        public IReadOnlyList<AcceptedTermsEdition>? LastTermsShown { get; private set; }

        public Task<SubscriptionPurchaseResult> StartPurchaseForTenantAsync(
            TenantId tenant, PlatformActorId buyer, BillingPeriod period, string? resultUrl,
            IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
        {
            LastTenant = tenant;
            LastPeriod = period;
            LastTermsShown = acceptedTermsShown;
            return Task.FromResult(PurchaseResult);
        }

        public Task<SubscriptionPurchaseResult> StartPurchaseForPractitionerAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, BillingPeriod period, string? resultUrl,
            IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
        {
            LastActor = actor;
            LastPeriod = period;
            LastResultUrl = resultUrl;
            LastTermsShown = acceptedTermsShown;
            return Task.FromResult(PurchaseResult);
        }

        public Task<SubscriptionCancellationResult> RequestCancellationForPractitionerAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(new SubscriptionCancellationResult(false, "not_used_by_this_test"));

        public Task<SubscriptionCancellationResult> RequestCancellationForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
            => Task.FromResult(new SubscriptionCancellationResult(false, "not_used_by_this_test"));

        public Exception? TermsThrow { get; set; }

        public Task<IReadOnlyList<AcceptedTermsEdition>> GetTermsInForceAsync(CancellationToken cancellationToken)
            => TermsThrow is not null ? Task.FromException<IReadOnlyList<AcceptedTermsEdition>>(TermsThrow) : Task.FromResult(Terms);

        // #6084 — not exercised by this page (the plan-comparison surface reads and purchases only).
        public Task<SignerIdentityResult> SetSignerIdentityForPractitionerAsync(
            FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
            => Task.FromResult(new SignerIdentityResult(false, "not_used_by_this_test"));

        public Task<SignerIdentityResult> SetSignerIdentityForTenantAsync(
            TenantId tenant, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
            => Task.FromResult(new SignerIdentityResult(false, "not_used_by_this_test"));
    }
}
