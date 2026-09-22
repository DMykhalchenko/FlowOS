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
    }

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

        Assert.True(cut.Find(".sas-primary").HasAttribute("disabled"));
    }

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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderDetail(string kind, Guid subjectId) =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SubscriptionDetailPage>(p => p
                .Add(x => x.Kind, kind)
                .Add(x => x.SubjectId, subjectId)));

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, "0a0a0a0a-0000-4000-8000-00000000c0de")], "test"))));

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
        bool dunningHeld = false) =>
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
            dunningHeld);

    // #5985/DEC-140 — the page's read gate is Support-level (DEC-138 §6); operator-action visibility is a
    // separate Operator-level question tracked on the same stub, matching the shape MetricsPageTests'
    // StubRoles already uses.
    private sealed class StubRoles(bool support, bool @operator = false) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(@operator);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(false);
    }
}
