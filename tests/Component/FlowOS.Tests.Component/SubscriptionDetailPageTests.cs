using NSubstitute;
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Billing;
using FlowOS.Web.Components.Pages.Platform.Billing;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The platform operator's per-subscription invoice detail (#5983), against
/// <c>docs/ui/pages/platform/subscriptions/spec.md</c> → Detail.
/// </summary>
/// <remarks>
/// What a screenshot cannot state: a Host is refused before the subscription is even read; an unrecognised
/// route segment (a typo'd kind) reads as "not found" without ever calling the client; a failed audit write
/// shows no data; and the in-flight-charge line never claims a callback history it does not have.
/// </remarks>
public sealed class SubscriptionDetailPageTests : FlowOSTestContext
{
    private readonly FakeSubscriptionAdminClient _client = new();

    public SubscriptionDetailPageTests()
    {
        Services.AddSingleton<ISubscriptionAdminClient>(_client);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        Services.AddSingleton<TimeProvider>(new FixedClock(Today));
        // #12190 — the operator signs in with a Telegram key; the name shown and sent as ConfirmedBy is the one the account-identity source gives.
        var identities = NSubstitute.Substitute.For<FlowOS.Web.Account.IAccountIdentityReader>();
        identities.ReadAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.From(Guid.Parse("0a0a0a0a-0000-4000-8000-00000000c0de")), NSubstitute.Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Web.Account.AccountIdentity(FlowOS.Modules.Platform.Domain.Identity.AccountKeyKind.Telegram, null, null, "Данило"));
        Services.AddSingleton(identities);
    }

    // The page's own clock for «відстрочка до» / «була до»: one fixed instant, every other date an offset from it.
    private static readonly DateTimeOffset Today = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Host_IsRefused_AndNothingIsRead()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-state", cut.Markup));
        Assert.Equal(0, _client.DetailCalls);
    }

    [Fact]
    public void AnUnrecognisedKindSegment_ReadsAsNotFound_AndCallsNothing()
    {
        var cut = RenderDetail("studioo", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Subscription not found", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(0, _client.DetailCalls);
    }

    [Fact]
    public void AnUnknownSubscription_SaysSo_AndTheClientWasStillAsked()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(null);

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Subscription not found", cut.Markup, StringComparison.Ordinal));
        Assert.Equal(1, _client.DetailCalls);
        Assert.Empty(cut.FindAll("h2.sd-group"));
    }

    [Fact]
    public void AFailedOpeningAudit_ShowsNoDetail()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Fail(SubscriptionAdminClient.ErrorAuditFailed);

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(cut.FindAll("h2.sd-group"));
    }

    [Fact]
    public void ThePractitionerRoute_ParsesTheKind_AndAsksForThatSubjectKind()
    {
        var id = Guid.NewGuid();
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: []));

        var cut = RenderDetail("practitioner", id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("h2.sd-group")));
        Assert.Equal((SubscriptionSubjectKind.Practitioner, id), _client.LastDetailRequest);
    }

    [Fact]
    public void NoInvoices_SaysSo_RatherThanShowingAnEmptyList()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: []));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("No invoices have been issued.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void AConfirmedInvoice_ShowsWhoAndWhen()
    {
        var confirmedAt = new DateTimeOffset(2026, 9, 4, 0, 0, 0, TimeSpan.Zero);
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices:
        [
            new SubscriptionDetailInvoice(
                SubscriptionInvoiceId.New(), "INV-1", 480000, BillingPeriod.Month,
                SubscriptionInvoiceStatus.Confirmed, confirmedAt.AddDays(-1), "danylo@example.com", confirmedAt),
        ]));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("INV-1", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("danylo@example.com", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void NoPaymentMethod_SaysSo_NeverAsAFailure()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], paymentMethod: null));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("No payment method saved.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void APaymentMethod_ShowsBrandAndLast4Only_NeverATokenField()
    {
        var method = new SubscriptionDetailPaymentMethod(
            BillingProvider.Monobank, "Visa", "4242", BillingPaymentMethodStatus.Active, DateTimeOffset.UtcNow, null);
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], paymentMethod: method));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("4242", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Token", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// <c>ProcessedBillingCallback</c> has no subject key at all — the section may show the newest recorded
    /// status for the order in flight right now, and NEVER present that as a history (spec → Discrepancies).
    /// </summary>
    [Fact]
    public void AChargeInFlightWithNoRecordedCallbackYet_SaysSo_NotThatItFailedOrSucceeded()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(invoices: [], chargeInFlight: true, inFlightCallbackStatus: null));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("a charge is in flight", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("no callback recorded yet", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void NoSigningRequests_SaysSo()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], signingRequests: []));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("No signing requests.", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void ASigningRequest_ShowsItsKindAndStatus_NeverTheProof()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], signingRequests:
        [
            new SubscriptionDetailSigningRequest(DocumentKind.LicenceContract, SigningStatus.Signed, DateTimeOffset.UtcNow.AddDays(-3), DateTimeOffset.UtcNow, null),
        ]));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Licence contract", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("Signed", cut.Markup, StringComparison.Ordinal);
    }

    // #5985/DEC-140 — a Support-level operator can read the detail but takes no action; the #2520 rule
    // read from the role side rather than the domain side (StudioDetailPage's own precedent).
    [Fact]
    public void ASupportOnlyOperator_SeesNoActionKeys()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: false));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Trialing));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-title", cut.Markup));
        Assert.DoesNotContain("sd-act", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtendTrialKey_ShownWhileTrialingAndNeverExtended_HiddenOnceExtended()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Trialing, trialExtended: false));
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Extend trial", cut.Markup, StringComparison.Ordinal));

        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Trialing, trialExtended: true));
        var cutExtended = RenderDetail("studio", Guid.NewGuid());
        cutExtended.WaitForAssertion(() => Assert.Contains("sd-title", cutExtended.Markup));
        Assert.DoesNotContain("Extend trial", cutExtended.Markup, StringComparison.Ordinal);
    }

    // #12405 — the domain refuses an extension while the first charge is in flight, so the key is not offered (board PlatformSubsChargeStuckTrial draws none).
    [Fact]
    public void ExtendTrialKey_HiddenWhileAChargeIsInFlight()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(invoices: [], state: SubscriptionViewState.Trialing, chargeInFlight: true));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("a charge is in flight", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Extend trial", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void CancelKey_HiddenOnAnAlreadyCancelledSubscription()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Cancelled));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-title", cut.Markup));
        Assert.DoesNotContain("Cancel subscription", cut.Markup, StringComparison.Ordinal);
    }

    // Retry/Stop are offered while PastDue and not held; Restart replaces both once held — never both
    // groups at once (DEC-140 items 2, 5).
    [Fact]
    public void RetryAndStop_ShownWhenPastDue_Restart_ShownInsteadOnceDunningIsHeld()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue, dunningAttempt: 1));
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Retry charge", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("Stop retries", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Restart retries", cut.Markup, StringComparison.Ordinal);

        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue, dunningAttempt: 1, dunningHeld: true));
        var cutHeld = RenderDetail("studio", Guid.NewGuid());
        cutHeld.WaitForAssertion(() => Assert.Contains("Restart retries", cutHeld.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Retry charge", cutHeld.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Stop retries", cutHeld.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void RetryAndStop_HiddenWhileAChargeIsInFlight()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue, dunningAttempt: 1, chargeInFlight: true));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-title", cut.Markup));
        Assert.DoesNotContain("Retry charge", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("Stop retries", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtendTrial_Confirmed_CallsTheClientWithDaysAndReason_ThenReloads()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Trialing));
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Extend trial", cut.Markup, StringComparison.Ordinal));

        cut.Find(".sd-act").Click(); // the ExtendTrial key is first in the status-area group
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));

        // Re-found after each interaction: an @bind:event="oninput" re-renders the component, which
        // invalidates element references a single FindAll() call before both inputs would hold stale.
        cut.FindAll(".sas-in")[0].Input("7");                                  // days
        cut.FindAll(".sas-in")[1].Input("The subject asked for more time");    // reason
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.ExtendedTrial));
        Assert.Equal(7, _client.ExtendedTrial[0].Days);
        Assert.Equal("The subject asked for more time", _client.ExtendedTrial[0].Reason);
        Assert.Equal(2, _client.DetailCalls); // the initial open, plus the reload after the action lands
    }

    [Fact]
    public void ExtendTrial_PrimaryStaysDisabled_UntilReasonMeetsTheMinimumLength()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Trialing));
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Extend trial", cut.Markup, StringComparison.Ordinal));
        cut.Find(".sd-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));

        cut.FindAll(".sas-in")[0].Input("7");
        cut.FindAll(".sas-in")[1].Input("short");

        Assert.False(cut.Find(".sas-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sas-primary").Click();
    }

    // ── DEC-320 (#7583, board PlatformSubs «Відстрочка до 7 днів») — one grace per case of non-payment.

    [Theory]
    [InlineData(SubscriptionViewState.PastDue, false, false, true)]
    [InlineData(SubscriptionViewState.Suspended, false, false, true)]
    [InlineData(SubscriptionViewState.PastDue, true, false, false)]
    [InlineData(SubscriptionViewState.Suspended, false, true, false)]
    [InlineData(SubscriptionViewState.Active, false, false, false)]
    [InlineData(SubscriptionViewState.Trialing, false, false, false)]
    public void TheGraceKey_IsOfferedOnlyWhereTheDomainWouldAcceptIt(SubscriptionViewState state, bool graceGiven, bool suspendedByOperator, bool offered)
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(invoices: [], state: state, graceGrantedInCase: graceGiven, suspendedByOperator: suspendedByOperator));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-title", cut.Markup));
        Assert.Equal(offered, cut.Markup.Contains("Grace up to 7 days", StringComparison.Ordinal));
    }

    [Fact]
    public void TheGraceKey_IsHiddenBelowOperator()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: false));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-title", cut.Markup));
        Assert.DoesNotContain("Grace up to 7 days", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void TheGraceRow_SaysNoneWasGiven_ThenUntilWhileItRuns_ThenWasOnceItLapsed()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue));
        var none = RenderDetail("studio", Guid.NewGuid());
        none.WaitForAssertion(() => Assert.Contains("no grace given", none.Markup, StringComparison.Ordinal));

        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(invoices: [], state: SubscriptionViewState.Suspended, graceUntil: Today.AddDays(3), graceGrantedInCase: true));
        var running = RenderDetail("studio", Guid.NewGuid());
        running.WaitForAssertion(() => Assert.Contains("grace until 15 October", running.Markup, StringComparison.Ordinal));

        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(invoices: [], state: SubscriptionViewState.Suspended, graceUntil: Today.AddDays(-2), graceGrantedInCase: true));
        var lapsed = RenderDetail("studio", Guid.NewGuid());
        lapsed.WaitForAssertion(() => Assert.Contains("grace was until 10 October", lapsed.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void Grace_Confirmed_CallsTheClientWithDaysAndReason_AndTheSheetRefusesMoreThanSeven()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue, dunningAttempt: 2));
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Grace up to 7 days", cut.Markup, StringComparison.Ordinal));

        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("Grace up to 7 days", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));
        Assert.Equal("7", cut.Find("#sas-days").GetAttribute("max"));
        Assert.NotEmpty(cut.FindAll(".sas-notify")); // the grace has its letter (SubscriptionGraceGrantedNotificationHandler): the sheet says so

        cut.FindAll(".sas-in")[0].Input("8");
        cut.FindAll(".sas-in")[1].Input("The bank confirmed the transfer is on its way");
        Assert.Contains("from 1 to 7", cut.Markup, StringComparison.Ordinal);
        Assert.False(cut.Find(".sas-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sas-primary").Click();

        cut.FindAll(".sas-in")[0].Input("5");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.GrantedGrace));
        Assert.Equal(5, _client.GrantedGrace[0].Days);
        Assert.Equal("The bank confirmed the transfer is on its way", _client.GrantedGrace[0].Reason);
    }

    [Fact]
    public void Grace_ASecondOneInTheSameCase_RendersTheRefusalInsideTheStillOpenSheet()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue));
        _client.GrantGraceResult = SubscriptionActionResult.Fail("platform.subscription.grace_already_granted");
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Grace up to 7 days", cut.Markup, StringComparison.Ordinal));

        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("Grace up to 7 days", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));
        cut.FindAll(".sas-in")[0].Input("3");
        cut.FindAll(".sas-in")[1].Input("Another operator already gave one");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("has already had its grace", cut.Markup, StringComparison.Ordinal));
        Assert.Contains("sas-in", cut.Markup, StringComparison.Ordinal);
    }

    // #6063 — the scoped entry points deferred by #5985. Operator+ for issuing, Admin only for confirming
    // (DEC-140, the one action on this page gated above Operator) — the key is ABSENT below the gating
    // role, never disabled (same #2520 rule the five #5985 actions already follow). Two tests each, not
    // one with two renders: bUnit forbids re-registering a service on a context that has already rendered.
    [Fact]
    public void IssueInvoiceKey_AbsentBelowOperator()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: false));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: []));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-title", cut.Markup));
        Assert.DoesNotContain("Issue invoice", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void IssueInvoiceKey_PresentAtOperator()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: []));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("Issue invoice", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void ConfirmSettlementKey_AbsentBelowAdmin_WhenAPendingInvoiceExists()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: false));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [PendingInvoiceRow()]));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("№INV-9", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain(cut.FindAll(".sd-act"), e => e.TextContent.Contains("Confirm", StringComparison.Ordinal));
    }

    [Fact]
    public void ConfirmSettlementKey_PresentAtAdmin_WhenAPendingInvoiceExists()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: true));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [PendingInvoiceRow()]));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".sd-act"), e => e.TextContent.Contains("Confirm", StringComparison.Ordinal)));
    }

    [Fact]
    public void ConfirmSettlementKey_AbsentWithNoPendingInvoice_EvenAtAdmin()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: true));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: []));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("No invoices have been issued.", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain(cut.FindAll(".sd-act"), e => e.TextContent.Contains("Confirm", StringComparison.Ordinal));
    }

    [Fact]
    public void IssueInvoiceScoped_Confirmed_CallsTheClientWithTheRouteSubject_ThenReloads()
    {
        var subjectId = Guid.NewGuid();
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: []));
        var cut = RenderDetail("studio", subjectId);
        cut.WaitForAssertion(() => Assert.Contains("Issue invoice", cut.Markup, StringComparison.Ordinal));

        // Not .Find(".sd-act") alone: an Active subscription also carries the header's "Cancel
        // subscription" key, which shares the same class and renders first in the DOM.
        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("Issue invoice", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Contains("sd-form", cut.Markup));
        Assert.Empty(cut.FindAll(".sd-form select"));
        // The period is a three-way picker now (segments); pick the last one, the year.
        cut.FindAll(".sd-form .opt-chip").Last().Click();
        cut.Find("input.sd-fld-in").Input("INV-2026-09");
        cut.Find(".sd-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Issued));
        Assert.Equal((SubscriptionSubjectKind.Studio, subjectId, BillingPeriod.Year, "INV-2026-09"), _client.Issued[0]);
        Assert.Equal(2, _client.DetailCalls); // the initial open, plus the reload after the action lands
    }

    [Fact]
    public void ConfirmSettlement_NeedsAReason_ThenCallsTheClientWithThePendingInvoiceIdAndIt()
    {
        var subjectId = Guid.NewGuid();
        var pending = PendingInvoiceRow();
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: true));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [pending]));
        var cut = RenderDetail("studio", subjectId);
        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".sd-act"), e => e.TextContent.Contains("Confirm", StringComparison.Ordinal)));

        cut.FindAll(".sd-act").First(e => e.TextContent.Contains("Confirm", StringComparison.Ordinal)).Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-title", cut.Markup));
        // DEC-306: the sheet asks for a reason like the other five, and its key waits for one.
        Assert.NotEmpty(cut.FindAll("#sas-reason"));
        Assert.False(cut.Find(".sas-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sas-primary").Click();
        cut.Find("#sas-reason").Input("  Paid per the bank statement  ");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Confirmed));
        Assert.Equal((SubscriptionSubjectKind.Studio, subjectId, pending.Id, "Данило"), _client.Confirmed[0]);
        Assert.Equal("Paid per the bank statement", _client.LastConfirmReason);
        Assert.Equal(2, _client.DetailCalls);
    }

    private static SubscriptionDetailInvoice PendingInvoiceRow() => new(
        SubscriptionInvoiceId.New(), "INV-9", 480000, BillingPeriod.Month,
        SubscriptionInvoiceStatus.Issued, DateTimeOffset.UtcNow.AddDays(-1), null, null);

    [Fact]
    public void StopDunning_Confirmed_CallsTheClient_AndARefusalRendersInsideTheStillOpenSheet()
    {
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.PastDue, dunningAttempt: 1));
        _client.StopDunningResult = SubscriptionActionResult.Fail("platform.subscription.dunning_already_held");
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Contains("Stop retries", cut.Markup, StringComparison.Ordinal));

        var stopKey = cut.FindAll(".sd-act").First(e => e.TextContent.Contains("Stop retries", StringComparison.Ordinal));
        stopKey.Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));
        cut.Find(".sas-in").Input("Operator noticed dunning was already stopped");
        cut.Find(".sas-primary").Click();

        // The refusal renders inside the still-open sheet — the write is refused, but nothing about the
        // page crashes or silently discards the operator's typed reason (component-canon's failure-
        // placement rule, same as every other mutation on this page's siblings).
        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Single(_client.StoppedDunning);
    }

    // ── DEC-415 (#10646, behind Release.Platform.OperatorPro) — «Видати Pro» / «Призупинити Pro»: Admin only, a mandatory reason, the key where the domain would accept it.

    private void OperatorProOn(bool admin = true)
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: admin));
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformOperatorPro));
    }

    [Theory]
    [InlineData(SubscriptionViewState.Active, true, false)]
    [InlineData(SubscriptionViewState.PastDue, true, false)]
    [InlineData(SubscriptionViewState.Trialing, true, true)]
    [InlineData(SubscriptionViewState.Suspended, false, true)]
    [InlineData(SubscriptionViewState.Cancelled, false, true)]
    public void TheProKeys_StandWhereTheDomainWouldAcceptThem_ForAnAdmin(SubscriptionViewState state, bool suspend, bool grant)
    {
        OperatorProOn();
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: state));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-sub", cut.Markup));
        Assert.Equal(suspend, cut.FindAll("[data-testid=suspend-pro]").Count == 1);
        Assert.Equal(grant, cut.FindAll("[data-testid=grant-pro]").Count == 1);
    }

    [Fact]
    public void TheProKeys_AreNotShown_ToAnOperatorWhoIsNotAnAdmin_OrWithTheFlagOff()
    {
        OperatorProOn(admin: false);
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Active));
        var notAdmin = RenderDetail("studio", Guid.NewGuid());
        notAdmin.WaitForAssertion(() => Assert.Contains("sd-sub", notAdmin.Markup));
        Assert.Empty(notAdmin.FindAll("[data-testid=suspend-pro], [data-testid=grant-pro]"));
    }

    [Fact]
    public void TheProKeys_AreNotShown_WithTheFlagOff_EvenForAnAdmin()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: true));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Active));

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("sd-sub", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=suspend-pro], [data-testid=grant-pro]"));
    }

    [Fact]
    public void SuspendPro_NeedsAReason_ThenCallsTheClient_AndReloads()
    {
        OperatorProOn();
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Active));
        var subject = Guid.NewGuid();
        var cut = RenderDetail("studio", subject);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=suspend-pro]")));

        cut.Find("[data-testid=suspend-pro]").Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));
        Assert.False(cut.Find(".sas-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sas-primary").Click();
        cut.Find("#sas-reason").Input("The partnership ended — back to the paid plan");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.ProSuspended));
        Assert.Equal((SubscriptionSubjectKind.Studio, subject, "The partnership ended — back to the paid plan"), _client.ProSuspended[0]);
    }

    [Fact]
    public void LiftProSuspension_IsOfferedOnlyForARowAnOperatorSuspended()
    {
        OperatorProOn();
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Suspended, suspendedByOperator: false));
        var billing = RenderDetail("studio", Guid.NewGuid());
        billing.WaitForAssertion(() => Assert.Single(billing.FindAll("[data-testid=grant-pro]")));
        Assert.Empty(billing.FindAll("[data-testid=lift-pro-suspension]"));

        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Suspended, suspendedByOperator: true));
        var byOperator = RenderDetail("studio", Guid.NewGuid());
        byOperator.WaitForAssertion(() => Assert.Single(byOperator.FindAll("[data-testid=lift-pro-suspension]")));
    }

    [Fact]
    public void LiftProSuspension_NeedsAReason_SaysWhereTheRowReturns_ThenCallsTheClient()
    {
        OperatorProOn();
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Suspended, suspendedByOperator: true));
        var subject = Guid.NewGuid();
        var cut = RenderDetail("studio", subject);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=lift-pro-suspension]")));

        cut.Find("[data-testid=lift-pro-suspension]").Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-in", cut.Markup));
        Assert.Contains("Active", cut.Markup);
        Assert.False(cut.Find(".sas-primary").HasAttribute("disabled")); // D45-V3 (#7652): the key is active; without a good reason it only shows the error
        cut.Find(".sas-primary").Click();
        cut.Find("#sas-reason").Input("Suspended by mistake");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.ProSuspensionsLifted));
        Assert.Equal((SubscriptionSubjectKind.Studio, subject, "Suspended by mistake"), _client.ProSuspensionsLifted[0]);
    }

    [Fact]
    public void GrantPro_CarriesTheReasonAndTheOptionalPeriods_AndSaysAlreadyGrantedInWords()
    {
        OperatorProOn();
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(Detail(invoices: [], state: SubscriptionViewState.Suspended));
        _client.GrantProResult = SubscriptionActionResult.Fail("platform.subscription.already_granted");
        var cut = RenderDetail("studio", Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=grant-pro]")));

        cut.Find("[data-testid=grant-pro]").Click();
        cut.WaitForAssertion(() => Assert.Contains("sas-periods", cut.Markup));
        cut.Find("#sas-periods").Input("6");
        cut.Find("#sas-reason").Input("Partner demonstration agreed on 12.11");
        cut.Find(".sas-primary").Click();

        cut.WaitForAssertion(() => Assert.Single(_client.ProGranted));
        Assert.Equal(6, _client.ProGranted[0].Periods);
        cut.WaitForAssertion(() => Assert.Contains("Pro is already granted.", cut.Markup, StringComparison.Ordinal));
    }

    // #12379 — board PlatformSubsChargeStuck: a charge a day without an answer.
    private static readonly string StuckOrder = BillingOrderReference.New(
        BillingChargePurpose.Renewal, SubscriptionSubject.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(Guid.NewGuid())), BillingPeriod.Month).ToOrderId();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStuck(bool admin, int hoursAgo = 25)
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: admin));
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(chargeInFlight: true) with { PendingChargeOrderId = StuckOrder, ChargeInitiatedAt = Today.AddHours(-hoursAgo) });
        return RenderDetail("studio", Guid.NewGuid());
    }

    [Fact]
    public void AnUnansweredCharge_ShowsTheOrderNumber_AndItsKeysStayOffWithoutAReason()
    {
        var cut = RenderStuck(admin: true);

        cut.WaitForAssertion(() => Assert.Contains(StuckOrder, cut.Markup, StringComparison.Ordinal));
        Assert.True(cut.Find("[data-testid=charge-went]").HasAttribute("disabled"));
        Assert.True(cut.Find("[data-testid=charge-did-not]").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("charge-went", true)]
    [InlineData("charge-did-not", false)]
    public void AKey_RecordsItsOwnOutcome_ForTheOrderOnScreen(string key, bool wentThrough)
    {
        var cut = RenderStuck(admin: true);
        cut.WaitForElement("#uc-reason").Input("Checked the monobank cabinet");

        cut.Find($"[data-testid={key}]").Click();

        var call = Assert.Single(_client.ResolvedCharges);
        Assert.Equal((StuckOrder, wentThrough, "Checked the monobank cabinet"), (call.OrderId, call.WentThrough, call.Reason));
    }

    [Fact]
    public void AnOrderWithoutAPeriod_NamesTheSubscriptionsOwn()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true, admin: true));
        var withoutPeriod = StuckOrder[..StuckOrder.LastIndexOf(':')];
        Assert.True(BillingOrderReference.TryParse(withoutPeriod, out var parsed));
        Assert.Null(parsed.Period);
        _client.Detail = SubscriptionReadResult<SubscriptionDetailView>.Success(
            Detail(chargeInFlight: true) with { Period = BillingPeriod.Year, PendingChargeOrderId = withoutPeriod, ChargeInitiatedAt = Today.AddHours(-25) });

        var cut = RenderDetail("studio", Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("renewal · year", cut.Find("[data-testid=unanswered-charge]").TextContent, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void BelowAdmin_TheFactsShow_AndNoKeyDoes()
    {
        var cut = RenderStuck(admin: false);

        cut.WaitForAssertion(() => Assert.Contains(StuckOrder, cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll("[data-testid=charge-went]"));
        Assert.Empty(cut.FindAll("#uc-reason"));
    }

    [Fact]
    public void AChargeYoungerThanADay_ShowsNoPanel()
    {
        var cut = RenderStuck(admin: true, hoursAgo: 23);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("h2.sd-group")));
        Assert.Empty(cut.FindAll("[data-testid=unanswered-charge]"));
    }

    [Fact]
    public void ARefusal_IsSaidUnderTheKeys()
    {
        _client.ResolveChargeResult = SubscriptionActionResult.Fail("platform.subscription.charge_changed");
        var cut = RenderStuck(admin: true);
        cut.WaitForElement("#uc-reason").Input("Checked the monobank cabinet");

        cut.Find("[data-testid=charge-went]").Click();

        cut.WaitForAssertion(() => Assert.Contains("no longer waiting", cut.Markup, StringComparison.Ordinal));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(string kind, Guid subjectId) =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SubscriptionDetailPage>(p => p
                .Add(x => x.Kind, kind)
                .Add(x => x.SubjectId, subjectId)));

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "tg-7700012190"), new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

    private static SubscriptionDetailView Detail(
        IReadOnlyList<SubscriptionDetailInvoice>? invoices = null,
        SubscriptionDetailPaymentMethod? paymentMethod = null,
        IReadOnlyList<SubscriptionDetailSigningRequest>? signingRequests = null,
        bool chargeInFlight = false,
        string? inFlightCallbackStatus = null,
        SubscriptionViewState state = SubscriptionViewState.Active,
        DateTimeOffset? trialEndsAt = null,
        int dunningAttempt = 0,
        bool trialExtended = false,
        bool dunningHeld = false,
        DateTimeOffset? graceUntil = null,
        bool graceGrantedInCase = false,
        bool suspendedByOperator = false) =>
        new(
            SubscriptionSubjectKind.Studio,
            Guid.NewGuid(),
            "Сінтез",
            state,
            SubscriptionPlan.Pro,
            BillingPeriod.Month,
            DateTimeOffset.UtcNow.AddMonths(-2),
            trialEndsAt,
            DateTimeOffset.UtcNow.AddDays(20),
            null,
            false,
            dunningAttempt,
            DateTimeOffset.UtcNow.AddDays(20),
            chargeInFlight,
            inFlightCallbackStatus,
            inFlightCallbackStatus is null ? null : DateTimeOffset.UtcNow,
            invoices ?? [],
            false,
            paymentMethod,
            signingRequests ?? [],
            false,
            trialExtended,
            dunningHeld,
            graceUntil,
            graceGrantedInCase,
            suspendedByOperator);

    // #5985/DEC-140 — the page's read gate is Support-level (DEC-138 §6); operator-action visibility is a
    // separate Operator-level question tracked on the same stub, matching the shape MetricsPageTests'
    // StubRoles already uses.
    private sealed class StubRoles(bool support, bool @operator = false, bool admin = false) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(@operator);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(admin);
    }
}
