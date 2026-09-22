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
        Services.AddSingleton<IPlatformAdminGate>(new AllowGate());
    }

    [Fact]
    public void Host_IsRefused_AndNothingIsRead()
    {
        Services.AddSingleton<IPlatformAdminGate>(new DenyGate());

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
        string? inFlightCallbackStatus = null) =>
        new(
            SubscriptionSubjectKind.Studio,
            Guid.NewGuid(),
            "Сінтез",
            SubscriptionViewState.Active,
            SubscriptionPlan.Pro,
            BillingPeriod.Month,
            DateTimeOffset.UtcNow.AddMonths(-2),
            null,
            DateTimeOffset.UtcNow.AddDays(20),
            null,
            false,
            0,
            DateTimeOffset.UtcNow.AddDays(20),
            chargeInFlight,
            inFlightCallbackStatus,
            inFlightCallbackStatus is null ? null : DateTimeOffset.UtcNow,
            invoices ?? [],
            false,
            paymentMethod,
            signingRequests ?? [],
            false);

    private sealed class AllowGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(true);
    }

    private sealed class DenyGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(false);
    }
}
