using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3221 (3184a/3184b) — the «Підписка» body. Guards the spec's load-bearing distinctions:
// Free (no subscription row) is a SUCCESS state, never the error state; a read FAILURE is the error
// state, never rendered as the free plan; the card shows brand + masked last-TWO with no expiry; and
// invoice history is honestly empty (feature #334). Cancel action tests (#4482) guard the deferred-
// cancellation contract: the button schedules, never marks itself cancelled locally, and re-reads through
// the client on both success and failure. Assertions key on the invariant (English) resx values, matching
// the peer settings-body tests' culture.
public sealed class SubscriptionSettingsBodyTests : FlowOSTestContext
{
    private readonly FakeSubscriptionBillingClient _client = new();
    private readonly FakeSigningClient _signingClient = new();

    public SubscriptionSettingsBodyTests()
    {
        Services.AddSingleton<ISubscriptionBillingClient>(_client);
        Services.AddSingleton<ISigningClient>(_signingClient);
    }

    [Fact]
    public void Free_Renders_FreePlan_And_Unlock_Not_Error_Not_Card()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Without Pro", visible);
            // Free is a successful read of "no subscription" — never the error state.
            Assert.DoesNotContain("Couldn't load", visible);
            // No card section for a subject with no subscription.
            Assert.DoesNotContain("sub-card", cut.Markup);
            Assert.DoesNotContain("Payment method", visible);
        });
    }

    // #7064 — the persistent tariffs link moved here from the retired «Білінг» body; present whatever the plan state.
    [Theory]
    [InlineData(false, "/practitioner/settings/billing/plans")]
    [InlineData(true, "/admin/settings/billing/plans")]
    public void TariffsLink_IsPersistentAndPointsToAPageTheSubjectCanOpen(bool studio, string expectedHref)
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderBody(studio ? new TenantId(Guid.NewGuid()) : null);

        cut.WaitForAssertion(() =>
        {
            var tariffs = cut.FindAll("a.asr").Single(a => a.TextContent.Contains("Plans and pricing"));
            Assert.Equal(expectedHref, tariffs.GetAttribute("href"));
        });
    }

    // D23-R1 / #7445 — the way back in is the dock key «Активувати Pro», and it goes to a page the subject can open.
    [Theory]
    [InlineData(false, "/practitioner/settings/billing/plans")]
    [InlineData(true, "/admin/settings/billing/plans")]
    public async Task ActivatePro_IsTheDockKey_AndLinksToAPageTheSubjectCanOpen(bool studio, string expectedHref)
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderBody(studio ? new TenantId(Guid.NewGuid()) : null);

        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("Activate Pro", key.Label);
        Assert.Equal(FlowOS.Web.Components.DockKeyKind.Primary, key.Kind);
        Assert.Empty(cut.FindAll("a.sub-assist"));

        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        Assert.EndsWith(expectedHref, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void FreeSpace_ShowsTheWeeklyLimitsAsBars_AnExhaustedOneInRed()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        Rentals.Quota = new(1, 1);
        Online.Answer = new FlowOS.Web.Scheduling.OnlineWeekQuota(1, true, default, 0);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            var halls = cut.Find("[data-limit=halls]");
            Assert.Contains("1 of 1", halls.TextContent);
            Assert.Contains("sub-limit--over", halls.ClassList);
            Assert.Equal("1", halls.QuerySelector("progress")!.GetAttribute("value"));

            var online = cut.Find("[data-limit=online]");
            Assert.Contains("0 of 1", online.TextContent);
            Assert.DoesNotContain("sub-limit--over", online.ClassList);
            Assert.Equal("0", online.QuerySelector("progress")!.GetAttribute("value"));

            Assert.Contains("without a limit", cut.Find("[data-unlimited=halls]").TextContent);
            Assert.Contains("without a limit", cut.Find("[data-unlimited=online]").TextContent);
        });
    }

    [Fact]
    public void FreeTeacher_ShowsOnlyTheOnlineClasses_ForTheirOwnActor()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        Online.Answer = new FlowOS.Web.Scheduling.OnlineWeekQuota(3, true, default, 2);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("2 of 3", cut.Find("[data-limit=online]").TextContent);
            Assert.Empty(cut.FindAll("[data-limit=halls]"));
        });
        var call = Assert.Single(Online.Calls);
        Assert.Null(call.Tenant);
        Assert.NotNull(call.Actor);
        Assert.Empty(Rentals.QuotaAskedBy);
    }

    [Fact]
    public void Pro_ShowsNoLimits_AndNoDockKey()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains("Visa", cut.Markup));
        Assert.Empty(cut.FindAll("[data-limit]"));
        Assert.Empty(Online.Calls);
        Assert.Null(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current);
    }

    // #11972 (board TariffTrial, owner choice 02.12) — a space's running no-card trial is told how to keep Pro, sees what Pro
    // gives, and gets the key «Get Pro» to the plans page. The trial end is a fixed instant far ahead, so the test does not age.
    [Fact]
    public async Task ASpacesNoCardTrial_ShowsHowToKeepPro_AndTheKeyToBuyIt()
    {
        var trialEnds = new DateTimeOffset(2099, 12, 8, 12, 0, 0, TimeSpan.Zero);
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, trialEnds, null, null, null, null, false, true, CanBuyDuringTrial: true);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Equal("No card added", cut.Find("[data-testid=trial-no-card]").TextContent));
        Assert.Contains("The paid period starts on 8 December", cut.Find(".sub-trial-note").TextContent);
        Assert.DoesNotContain("No payment method added", cut.Markup);
        Assert.Contains("available", cut.Find("[data-unlimited=online-payments]").TextContent);
        // Staging walk 02.12: while Pro is live the week's quota answers no limit; the rows must not depend on it.
        Assert.Contains("without a limit", cut.Find("[data-unlimited=halls]").TextContent);
        Assert.Contains("without a limit", cut.Find("[data-unlimited=online]").TextContent);
        Assert.Empty(cut.FindAll("[data-limit]"));

        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("Get Pro", key.Label);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        Assert.EndsWith("/admin/settings/billing/plans", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #11976 — a teacher's no-card trial is offered the same key, and it leads to HER plans page, where she can buy.
    [Fact]
    public async Task ATeachersNoCardTrial_GetsTheKey_ToHerOwnPlansPage()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, new DateTimeOffset(2099, 12, 8, 12, 0, 0, TimeSpan.Zero), null, null, null, null, false, true,
            CanBuyDuringTrial: true);

        var cut = RenderBody(null);

        cut.WaitForAssertion(() => Assert.Equal("No card added", cut.Find("[data-testid=trial-no-card]").TextContent));
        // A teacher offers no halls (D23-R1): «З Pro» names the online classes, never the halls.
        Assert.NotEmpty(cut.FindAll("[data-unlimited=online]"));
        Assert.Empty(cut.FindAll("[data-unlimited=halls]"));
        var key = Assert.Single(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        Assert.EndsWith("/practitioner/settings/billing/plans", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // A trial that cannot buy (the subscription says so: a card is on file, or a purchase is in flight) keeps the old state —
    // the plain «no payment method» line and no key — for a space and a teacher alike.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATrialThatCannotBuyHere_KeepsThePlainLine_AndNoKey(bool studio)
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, new DateTimeOffset(2099, 12, 8, 12, 0, 0, TimeSpan.Zero), null, null, null, null, false, true,
            CanBuyDuringTrial: false);

        var cut = RenderBody(studio ? new TenantId(Guid.NewGuid()) : null);

        cut.WaitForAssertion(() => Assert.Contains("sub-muted", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=trial-no-card]"));
        Assert.Null(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current);
    }

    // #11972 (board TariffExtend, owner 02.12: «якщо Pro діє, його можна продовжити») — a space's paid Pro shows its card, the note on
    // when an extension would start, what Pro gives, and the key «Extend Pro» to the plans page.
    [Fact]
    public async Task ASpacesLivePro_CanBeExtended_FromItsCurrentEnd()
    {
        var periodEnd = new DateTimeOffset(2099, 1, 15, 12, 0, 0, TimeSpan.Zero);
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null, periodEnd, null, "Visa", "50", false, true, CanExtend: true);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains("The new period starts on 15 January", cut.Find("[data-testid=extend-note]").TextContent));
        Assert.Contains("Visa", cut.Find(".sub-card").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=trial-no-card]"));
        Assert.Contains("available", cut.Find("[data-unlimited=online-payments]").TextContent);
        // Staging walk 02.12: while Pro is live the week's quota answers no limit; the rows must not depend on it.
        Assert.Contains("without a limit", cut.Find("[data-unlimited=halls]").TextContent);
        Assert.Contains("without a limit", cut.Find("[data-unlimited=online]").TextContent);

        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        var key = Assert.Single(dock.Current!.Keys!);
        Assert.Equal("Extend Pro", key.Label);
        await cut.InvokeAsync(() => key.OnClick.InvokeAsync());
        Assert.EndsWith("/admin/settings/billing/plans", Services.GetRequiredService<NavigationManager>().Uri);
    }

    // #12093 (board TariffNoCard): the card can no longer be charged. The page says until when Pro works, that there is no card, and what to
    // do; the key is still «Extend Pro», which is how a card is added.
    [Fact]
    public async Task AProWhoseCardIsGone_SaysUntilWhenItWorks_AndHowToKeepIt()
    {
        var periodEnd = new DateTimeOffset(2099, 1, 14, 12, 0, 0, TimeSpan.Zero);
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null, periodEnd, null, null, null, false, true, CanExtend: true, EndsForLackOfCardAt: periodEnd);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Equal("Pro works until 14 January.", cut.Find(".sub-status-meta").TextContent.Trim()));
        Assert.Equal("No card added", cut.Find("[data-testid=card-missing]").TextContent.Trim());
        Assert.Equal(
            "Extend Pro to add a card. Without one Pro stops on 14 January. The new period starts the same day.",
            cut.Find("[data-testid=card-missing-note]").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=extend-note]"));
        Assert.Single(cut.FindAll("[data-unlimited=online-payments]"));
        Assert.Single(cut.FindAll(".sub-cancel-link"));

        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        Assert.Equal("Extend Pro", Assert.Single(dock.Current!.Keys!).Label);
        await cut.InvokeAsync(() => Task.CompletedTask);
    }

    // #12093 — a trial whose card is gone says the same and offers the same key: the text asks to extend, so the key must not say «buy».
    [Fact]
    public void ATrialWhoseCardIsGone_AlsoOffersTheExtendKey()
    {
        var trialEnd = new DateTimeOffset(2099, 1, 14, 12, 0, 0, TimeSpan.Zero);
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Trialing, trialEnd, null, null, null, null, false, true,
            CanBuyDuringTrial: true, CanExtend: true, EndsForLackOfCardAt: trialEnd);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current));
        Assert.Equal("Extend Pro", Assert.Single(dock.Current!.Keys!).Label);
        Assert.Empty(cut.FindAll("[data-testid=trial-no-card]"));
    }

    // A live Pro that may not extend (PastDue, a grant free for good — the view says CanExtend false) gets no note and no key.
    [Fact]
    public void ALiveProThatMayNotExtend_HasNoNote_AndNoKey()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null, new DateTimeOffset(2099, 1, 15, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true,
            CanExtend: false);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains("Visa", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=extend-note]"));
        Assert.Null(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current);
    }

    [Fact]
    public void LimitsReadFailure_HidesTheSection_ItIsNotTheErrorState()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);
        Rentals.QuotaFailsWith = new InvalidOperationException("boom");

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains("Without Pro", cut.Markup));
        Assert.Empty(cut.FindAll("[data-limit]"));
        Assert.DoesNotContain("Couldn't load", cut.Markup);
    }

    private PremisesWizardHostTests.FakeRentalTermsClient Rentals => (PremisesWizardHostTests.FakeRentalTermsClient)Services.GetRequiredService<FlowOS.Web.Leasing.IRentalTermsClient>();

    private FakeOnlineWeekQuotaClient Online => (FakeOnlineWeekQuotaClient)Services.GetRequiredService<FlowOS.Web.Scheduling.IOnlineWeekQuotaClient>();

    [Fact]
    public void ClientFailure_Renders_Error_Not_FreePlan()
    {
        // The single most important distinction: a load FAILURE must not be shown as the free plan.
        _client.Throw = new InvalidOperationException("boom");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Couldn't load", visible);
            Assert.DoesNotContain("Without Pro", visible);
        });
    }

    [Fact]
    public void Active_Renders_Card_BrandAndMaskedLastTwo()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Pro active", visible);
            Assert.Contains("Visa", visible);
            // Masked last-TWO, never a fabricated four; no expiry is rendered (no source for it).
            Assert.Contains("•• 50", visible);
            Assert.Contains("Payment method", visible);
        });
    }

    // #7583, board TariffGrace — while the operator's grace runs the space reads its date, whether the case is still past due or has lapsed;
    // no failure banner beside it, no cancel row and no key.
    [Theory]
    [InlineData(SubscriptionViewState.PastDue)]
    [InlineData(SubscriptionViewState.Suspended)]
    public void ARunningGrace_ShowsItsDate_AndNothingToPress(SubscriptionViewState state)
    {
        _client.View = new SubscriptionBillingView(
            state, null, new DateTimeOffset(2099, 1, 8, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true,
            GraceRunsUntil: new DateTimeOffset(2099, 1, 22, 12, 0, 0, TimeSpan.Zero));

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Equal("grace until 22 January", cut.Find("[data-testid=grace-term]").TextContent));
        Assert.Equal("Pro", cut.Find(".sub-plan-name").TextContent);
        Assert.Equal("The payment failed. Pro access is kept while the grace period lasts.", cut.Find(".sub-trial-note").TextContent);
        Assert.Empty(cut.FindAll(".sub-status-head"));
        Assert.Empty(cut.FindAll(".sub-banner"));
        Assert.Empty(cut.FindAll(".sub-cancel-link"));
        Assert.Contains("•• 50", cut.Markup);
        Assert.Null(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current);
    }

    [Fact]
    public void PastDue_Renders_FixPayment_Banner_And_No_Cancel_Action()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.PastDue, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Mastercard", "18", false, true);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Payment failed", visible);
            Assert.Contains("sub-banner", cut.Markup);
            Assert.Contains("Update your payment method", visible);
            // ScheduleCancellation refuses PastDue (Subscription.cs) — no cancel action offered here.
            Assert.DoesNotContain("Cancel subscription", visible);
        });
    }

    [Fact]
    public void Cancelled_Renders_FreePlanNotice_Not_ActiveUntil()
    {
        // Status == Cancelled means the finalize sweep has ALREADY run (#4482) — access is off now, not
        // "until" some date. The pre-#4482 copy wrongly said "active until" here because nothing had ever
        // exercised the real terminal state; this guards the fix.
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Cancelled, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 7, 22, 12, 0, 0, TimeSpan.Zero), null, null, false, false);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Subscription cancelled", visible);
            Assert.Contains("free plan now", visible);
            Assert.DoesNotContain("Active until", visible);
        });
    }

    [Fact]
    public void CancelRequested_Renders_ActiveUntil_And_Hides_Cancel_Action()
    {
        // Scheduled (#4482) — Status is still Active, full access continues, but the meta text and the
        // absence of the cancel action must both reflect that leaving is already in motion.
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", CancelRequested: true, true);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Pro active", visible);
            Assert.Contains("Active until", visible);
            Assert.DoesNotContain("Cancel subscription", visible);
        });
    }

    [Fact]
    public void Active_ShowsCancelLink_ClickRevealsConfirm_WithEffectiveDate()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Cancel subscription", cut.Markup));

        cut.Find(".sub-cancel-link").Click();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Cancel your subscription?", visible);
            Assert.Contains("You'll keep Pro access until", visible);
        });
    }

    [Fact]
    public void ConfirmCancel_Success_ReReadsView_ShowsScheduledState()
    {
        var effectiveAt = new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero);
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Active, null, effectiveAt, null, "Visa", "50", false, true);
        _client.CancellationResult = new SubscriptionCancellationResult(true, null);
        // After a successful request the client's OWN state flips — the body must re-read it, not infer it.
        _client.FlipViewToCancelRequestedOnSuccess = true;

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Cancel subscription", cut.Markup));
        cut.Find(".sub-cancel-link").Click();
        cut.WaitForAssertion(() => Assert.Contains("Cancel your subscription?", cut.Markup));

        cut.Find(".sub-cancel-confirm-key--danger").Click();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            // The confirm panel is gone and the action itself is hidden — both driven by the RE-READ view,
            // not by the click handler marking anything locally.
            Assert.DoesNotContain("Cancel your subscription?", visible);
            Assert.DoesNotContain("Cancel subscription", visible);
            Assert.True(_client.CancellationRequested);
        });
    }

    [Fact]
    public void ConfirmCancel_Failure_ShowsError_KeepsSubscriptionActive()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);
        _client.CancellationResult = new SubscriptionCancellationResult(false, "platform.subscription.cancellation_already_scheduled");

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Cancel subscription", cut.Markup));
        cut.Find(".sub-cancel-link").Click();
        cut.WaitForAssertion(() => Assert.Contains("Cancel your subscription?", cut.Markup));

        cut.Find(".sub-cancel-confirm-key--danger").Click();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Couldn't cancel", visible);
            // A failed request must not silently drop into the scheduled/cancelled copy.
            Assert.Contains("Pro active", visible);
        });
    }

    [Fact]
    public void Paid_State_Shows_Honest_Invoices_Empty()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Invoice history will appear here later", visible);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(TenantId? tenant = null)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Practitioner"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<SubscriptionSettingsBody>(child => child.Add(c => c.Tenant, tenant)));
    }

    [Fact]
    public void Studio_Tenant_Uses_TenantPath_And_Renders()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));

        cut.WaitForAssertion(() =>
        {
            // The Studio subject reads through GetForTenantAsync, never the practitioner path.
            Assert.True(_client.TenantPathUsed);
            Assert.False(_client.PractitionerPathUsed);
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Pro active", visible);
            Assert.Contains("•• 50", visible);
        });
    }

    [Fact]
    public void Studio_Tenant_Cancel_Uses_TenantPath_Not_PractitionerPath()
    {
        _client.View = new SubscriptionBillingView(
            SubscriptionViewState.Active, null,
            new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);
        _client.CancellationResult = new SubscriptionCancellationResult(true, null);

        var cut = RenderBody(new TenantId(Guid.NewGuid()));
        cut.WaitForAssertion(() => Assert.Contains("Cancel subscription", cut.Markup));
        cut.Find(".sub-cancel-link").Click();
        cut.WaitForAssertion(() => Assert.Contains("Cancel your subscription?", cut.Markup));

        cut.Find(".sub-cancel-confirm-key--danger").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CancellationRequestedForTenant);
            Assert.False(_client.CancellationRequestedForPractitioner);
        });
    }

    // #5363 — «Документи до підпису». All four tests share this view: a Pro subscriber, since the section
    // only ever renders inside a subscription that grants Pro's own card/invoices siblings.
    [Fact]
    public void NoSigningRequests_HidesSection()
    {
        _client.View = ActiveView();
        _signingClient.Requests = [];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.DoesNotContain("sub-doc", cut.Markup));
    }

    [Fact]
    public void PendingRequest_ShowsSignAction_ClickStartsSession_ThenReReads()
    {
        _client.View = ActiveView();
        var requestId = DocumentSigningRequestId.New();
        _signingClient.Requests = [new SigningRequestView(requestId, DocumentKind.LicenceContract, null, SigningStatus.Pending, null, null, null)];
        _signingClient.OnStart = () => _signingClient.Requests =
            [new SigningRequestView(requestId, DocumentKind.LicenceContract, null, SigningStatus.AwaitingSignature, null, null, null)];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Sign", cut.Markup));

        cut.Find(".sub-doc-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_signingClient.StartedForPractitioner);
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            // The row is RE-READ after a successful start — it never flips to the new state locally.
            Assert.Contains("Upload the signed file", visible);
        });
    }

    [Fact]
    public void AwaitingSignature_Upload_SubmitsArtifact_ThenReReads()
    {
        _client.View = ActiveView();
        var requestId = DocumentSigningRequestId.New();
        _signingClient.Requests = [new SigningRequestView(requestId, DocumentKind.LicenceContract, null, SigningStatus.AwaitingSignature, null, null, null)];
        _signingClient.OnSubmit = () => _signingClient.Requests =
            [new SigningRequestView(requestId, DocumentKind.LicenceContract, null, SigningStatus.Signed, "CN=Test Signer", DateTimeOffset.UtcNow, null)];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Upload the signed file", cut.Markup));

        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("a signed artefact", "licence.p7s", contentType: "application/pkcs7-signature"));

        cut.WaitForAssertion(() =>
        {
            Assert.True(_signingClient.SubmittedForPractitioner);
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Signed", visible);
            Assert.Contains("CN=Test Signer", visible);
        });
    }

    [Fact]
    public void VerificationFailed_Renders_WarnStatus_And_Reason()
    {
        _client.View = ActiveView();
        _signingClient.Requests =
        [
            new SigningRequestView(
                DocumentSigningRequestId.New(), DocumentKind.LicenceContract, null,
                SigningStatus.VerificationFailed, null, null, "platform.signing.filekey_signer_identity_mismatch")
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Signature failed verification", visible);
            Assert.Contains("does not match the signer", visible);
            Assert.Contains("sub-dot--warn", cut.Markup);
        });
    }

    // #6038 — VerificationFailed offers Retry; a successful retry re-reads (same server-authoritative
    // rule as Start/Submit), landing on the AwaitingSignature row with its carried-forward attempt count.
    [Fact]
    public void VerificationFailed_ShowsAttemptCount_ClickRetries_ThenReReads()
    {
        _client.View = ActiveView();
        var requestId = DocumentSigningRequestId.New();
        _signingClient.Requests =
        [
            new SigningRequestView(
                requestId, DocumentKind.LicenceContract, null,
                SigningStatus.VerificationFailed, null, null, "platform.signing.filekey_signer_identity_mismatch",
                AttemptCount: 1)
        ];
        _signingClient.OnRetry = () => _signingClient.Requests =
            [new SigningRequestView(requestId, DocumentKind.LicenceContract, null, SigningStatus.AwaitingSignature, null, null, null, AttemptCount: 1)];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Attempt 1 of 5", cut.Markup));

        cut.Find(".sub-doc-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_signingClient.RetriedForPractitioner);
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            // The row is RE-READ after a successful retry — it never flips to AwaitingSignature locally —
            // and the carried-forward attempt count still shows on the re-read row.
            Assert.Contains("Upload the signed file", visible);
            Assert.Contains("Attempt 1 of 5", visible);
        });
    }

    // #6038 — a request cancelled by DocumentSigningRequest.RecordVerificationFailed's own exhaustion
    // branch (AttemptCount reaches 5) says so; an ordinary Cancelled request does not.
    [Fact]
    public void Cancelled_WithExhaustedAttempts_ShowsExhaustedMeta()
    {
        _client.View = ActiveView();
        _signingClient.Requests =
        [
            new SigningRequestView(
                DocumentSigningRequestId.New(), DocumentKind.LicenceContract, null,
                SigningStatus.Cancelled, null, null, "platform.signing.filekey_signer_identity_mismatch",
                AttemptCount: 5)
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Signing attempts exhausted", cut.Markup));
    }

    [Fact]
    public void Cancelled_WithoutExhaustedAttempts_ShowsGenericMeta()
    {
        _client.View = ActiveView();
        _signingClient.Requests =
        [
            new SigningRequestView(
                DocumentSigningRequestId.New(), DocumentKind.LicenceContract, null,
                SigningStatus.Cancelled, null, null, null)
        ];

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("This request was cancelled", cut.Markup);
            Assert.DoesNotContain("Signing attempts exhausted", cut.Markup);
        });
    }

    // #6084 — «Особа, що підписує». Rendered whenever the subject holds a subscription (any non-Free
    // state), before any signing request exists.
    [Fact]
    public void Free_HidesSignerSection()
    {
        _client.View = new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.DoesNotContain("Who signs", cut.Markup));
    }

    [Fact]
    public void Active_NoSignerIdentity_ShowsBlankForm_SaveIsActive_AndPressedEmptyNamesBothFields()
    {
        _client.View = ActiveView();

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Who signs", cut.Markup);
            Assert.False(cut.Find(".sub-signer-key").HasAttribute("disabled"));
        });

        cut.Find(".sub-signer-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("true", cut.Find("input[name='signer-full-name']").GetAttribute("aria-invalid"));
            Assert.NotNull(cut.Find("#signer-role-err"));
            Assert.NotNull(cut.Find("[data-testid=form-summary]"));
        });
    }

    [Fact]
    public void Active_WithSignerIdentity_PrefillsForm()
    {
        _client.View = ActiveView() with
        {
            SignerIdentity = new SignerIdentityView("Іваненко Іван Іванович", SignerRole.AuthorizedRepresentative, "1234567890")
        };

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Іваненко Іван Іванович", cut.Markup);
            Assert.Contains("1234567890", cut.Markup);
            var selected = cut.FindAll(".opt-chip--sel");
            Assert.Single(selected);
            Assert.Equal("Authorised representative", selected[0].TextContent.Trim());
        });
    }

    [Fact]
    public void SaveSignerIdentity_Succeeds_BackfillsViewAndSigningRequests()
    {
        _client.View = ActiveView();
        _signingClient.Requests = [];

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Who signs", cut.Markup));

        cut.Find("input[name=signer-full-name]").Change("Іваненко Іван Іванович");
        cut.FindAll(".opt-chip").First(c => c.TextContent.Trim() == "Account holder").Click();

        // #6038's own OnStart precedent for a fake side-effect fired from a re-read: swap the row set that
        // ListForPractitionerAsync returns as soon as the backfill call lands, mirroring what a real
        // backfilled PeriodAct request opening would look like from the UI's point of view.
        var backfilledId = DocumentSigningRequestId.New();
        _signingClient.OnBackfill = () => _signingClient.Requests =
            [new SigningRequestView(backfilledId, DocumentKind.PeriodAct, null, SigningStatus.Pending, null, null, null)];

        cut.Find(".sub-signer-key").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.SignerIdentitySetForPractitioner);
            Assert.Equal("Іваненко Іван Іванович", _client.LastSignerFullName);
            Assert.Equal(SignerRole.AccountHolder, _client.LastSignerRole);
            Assert.True(_signingClient.BackfilledForPractitioner);
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Signer details saved", visible);
            // The re-read after backfill picks up the row the backfill just opened.
            Assert.Contains("sub-doc", cut.Markup);
        });
    }

    [Fact]
    public void SaveSignerIdentity_Failure_ShowsError_NeverBackfills()
    {
        _client.View = ActiveView();
        _client.SignerIdentityResult = new SignerIdentityResult(false, "platform.subscription.invalid_transition");

        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.Contains("Who signs", cut.Markup));

        cut.Find("input[name=signer-full-name]").Change("Іваненко Іван Іванович");
        cut.FindAll(".opt-chip").First(c => c.TextContent.Trim() == "Account holder").Click();
        cut.Find(".sub-signer-key").Click();

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Couldn't save", visible);
            // A save failure must not re-drive the backfill — nothing succeeded to backfill FOR.
            Assert.False(_signingClient.BackfilledForPractitioner);
        });
    }

    private static SubscriptionBillingView ActiveView() => new(
        SubscriptionViewState.Active, null,
        new DateTimeOffset(2026, 8, 21, 12, 0, 0, TimeSpan.Zero), null, "Visa", "50", false, true);

    private sealed class FakeSubscriptionBillingClient : ISubscriptionBillingClient
    {
        public SubscriptionBillingView View { get; set; }
            = new(SubscriptionViewState.Free, null, null, null, null, null, false, false);

        public Exception? Throw { get; set; }
        public bool TenantPathUsed { get; private set; }
        public bool PractitionerPathUsed { get; private set; }
        public SubscriptionCancellationResult CancellationResult { get; set; } = new(true, null);
        public bool CancellationRequested { get; private set; }

        // #4890 — this body never renders the acceptance line (it is the settings read, not the checkout),
        // so the fake answers empty rather than pretending to a surface it does not have.
        public Task<IReadOnlyList<AcceptedTermsEdition>> GetTermsInForceAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AcceptedTermsEdition>>([]);
        public bool CancellationRequestedForTenant { get; private set; }
        public bool CancellationRequestedForPractitioner { get; private set; }
        public bool FlipViewToCancelRequestedOnSuccess { get; set; }

        public Task<SubscriptionBillingView> GetForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            PractitionerPathUsed = true;
            return Result();
        }

        public Task<SubscriptionBillingView> GetForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            TenantPathUsed = true;
            return Result();
        }

        public Task<SubscriptionPurchaseResult> StartPurchaseForTenantAsync(
            TenantId tenant, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId buyer, BillingPeriod period, string? resultUrl,
            IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
            => Task.FromResult(SubscriptionPurchaseResult.Fail("not_used_by_this_test"));

        public Task<SubscriptionPurchaseResult> StartPurchaseForPractitionerAsync(
            PlatformActorId actor, BillingPeriod period, string? resultUrl,
            IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
            => Task.FromResult(SubscriptionPurchaseResult.Fail("not_used_by_this_test"));

        public Task<SubscriptionCancellationResult> RequestCancellationForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            CancellationRequested = true;
            CancellationRequestedForPractitioner = true;
            ApplySuccessSideEffect();
            return Task.FromResult(CancellationResult);
        }

        public Task<SubscriptionCancellationResult> RequestCancellationForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            CancellationRequested = true;
            CancellationRequestedForTenant = true;
            ApplySuccessSideEffect();
            return Task.FromResult(CancellationResult);
        }

        // #6084
        public SignerIdentityResult SignerIdentityResult { get; set; } = new(true, null);
        public bool SignerIdentitySetForPractitioner { get; private set; }
        public bool SignerIdentitySetForTenant { get; private set; }
        public string? LastSignerFullName { get; private set; }
        public SignerRole? LastSignerRole { get; private set; }
        public string? LastSignerTaxId { get; private set; }

        public Task<SignerIdentityResult> SetSignerIdentityForPractitionerAsync(
            PlatformActorId actor, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
        {
            SignerIdentitySetForPractitioner = true;
            RecordSignerIdentity(fullName, role, taxIdentifier);
            return Task.FromResult(SignerIdentityResult);
        }

        public Task<SignerIdentityResult> SetSignerIdentityForTenantAsync(
            TenantId tenant, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
        {
            SignerIdentitySetForTenant = true;
            RecordSignerIdentity(fullName, role, taxIdentifier);
            return Task.FromResult(SignerIdentityResult);
        }

        private void RecordSignerIdentity(string fullName, SignerRole role, string? taxIdentifier)
        {
            LastSignerFullName = fullName;
            LastSignerRole = role;
            LastSignerTaxId = taxIdentifier;
            if (SignerIdentityResult.Success)
                View = View with { SignerIdentity = new SignerIdentityView(fullName, role, taxIdentifier) };
        }

        private void ApplySuccessSideEffect()
        {
            if (CancellationResult.Success && FlipViewToCancelRequestedOnSuccess)
                View = View with { CancelRequested = true };
        }

        private Task<SubscriptionBillingView> Result()
            => Throw is not null ? Task.FromException<SubscriptionBillingView>(Throw) : Task.FromResult(View);
    }

    // #5363 — the subject-check itself lives in the real SigningClient, not here; this fake only stands in
    // for the practitioner/tenant list+action surface the body drives, the same split FakeSubscriptionBillingClient
    // uses for its own subject paths.
    private sealed class FakeSigningClient : ISigningClient
    {
        public IReadOnlyList<SigningRequestView> Requests { get; set; } = [];
        public bool StartedForPractitioner { get; private set; }
        public bool StartedForTenant { get; private set; }
        public bool SubmittedForPractitioner { get; private set; }
        public bool SubmittedForTenant { get; private set; }
        public bool RetriedForPractitioner { get; private set; }
        public bool RetriedForTenant { get; private set; }
        public Action? OnStart { get; set; }
        public Action? OnSubmit { get; set; }
        public Action? OnRetry { get; set; }

        public Task<IReadOnlyList<SigningRequestView>> ListForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
            => Task.FromResult(Requests);

        public Task<IReadOnlyList<SigningRequestView>> ListForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
            => Task.FromResult(Requests);

        public Task<SigningActionResult> StartSigningSessionForPractitionerAsync(
            PlatformActorId actor, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        {
            StartedForPractitioner = true;
            OnStart?.Invoke();
            return Task.FromResult(SigningActionResult.Ok());
        }

        public Task<SigningActionResult> StartSigningSessionForTenantAsync(
            TenantId tenant, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        {
            StartedForTenant = true;
            OnStart?.Invoke();
            return Task.FromResult(SigningActionResult.Ok());
        }

        public Task<SigningActionResult> SubmitSignedArtifactForPractitionerAsync(
            PlatformActorId actor, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken)
        {
            SubmittedForPractitioner = true;
            OnSubmit?.Invoke();
            return Task.FromResult(SigningActionResult.Ok());
        }

        public Task<SigningActionResult> SubmitSignedArtifactForTenantAsync(
            TenantId tenant, DocumentSigningRequestId requestId, byte[] artifact, CancellationToken cancellationToken)
        {
            SubmittedForTenant = true;
            OnSubmit?.Invoke();
            return Task.FromResult(SigningActionResult.Ok());
        }

        public Task<SigningActionResult> RetrySigningForPractitionerAsync(
            PlatformActorId actor, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        {
            RetriedForPractitioner = true;
            OnRetry?.Invoke();
            return Task.FromResult(SigningActionResult.Ok());
        }

        public Task<SigningActionResult> RetrySigningForTenantAsync(
            TenantId tenant, DocumentSigningRequestId requestId, CancellationToken cancellationToken)
        {
            RetriedForTenant = true;
            OnRetry?.Invoke();
            return Task.FromResult(SigningActionResult.Ok());
        }

        // #6084
        public bool BackfilledForPractitioner { get; private set; }
        public bool BackfilledForTenant { get; private set; }
        public Action? OnBackfill { get; set; }

        public Task BackfillMissingSigningRequestsForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        {
            BackfilledForPractitioner = true;
            OnBackfill?.Invoke();
            return Task.CompletedTask;
        }

        public Task BackfillMissingSigningRequestsForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        {
            BackfilledForTenant = true;
            OnBackfill?.Invoke();
            return Task.CompletedTask;
        }
    }
}
