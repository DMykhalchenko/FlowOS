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
/// The platform operator's subscription ledger and comp surface (#4571), against its canon spec
/// (<c>docs/ui/pages/platform/subscriptions/spec.md</c>).
/// </summary>
/// <remarks>
/// The assertions that exist because neither a class diagram nor a screenshot can state them: that a
/// CANCELLED row offers no grant key (the aggregate refuses <c>GrantDiscount</c> on it, so a key there
/// would be an action that always fails — the #2520 shape), that a studio <c>Host</c> is refused the
/// page before the ledger is even read, and that an empty «Періодів» reaches the command as
/// <c>null</c> — an indefinite comp — rather than as a zero the domain would refuse.
/// </remarks>
public sealed class SubscriptionLedgerPageTests : FlowOSTestContext
{
    private readonly FakeSubscriptionAdminClient _client = new();

    public SubscriptionLedgerPageTests()
    {
        Services.AddSingleton<ISubscriptionAdminClient>(_client);
        Services.AddSingleton<IPlatformAdminGate>(new AllowPlatformAdminGate());
    }

    [Fact]
    public void Ledger_RendersFlatDividedRows_NotATableOrPanel()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.DoesNotContain("flow-panel", cut.Markup);
        Assert.DoesNotContain("flow-toolbar", cut.Markup);
        Assert.DoesNotContain("<table", cut.Markup);
    }

    /// <summary>
    /// <c>Subscription.GrantDiscount</c> refuses a cancelled subscription
    /// (<c>platform.subscription.invalid_transition</c>), so that row must offer nothing.
    /// </summary>
    [Fact]
    public void CancelledRow_OffersNoGrantKey_WhileAnActiveOneDoes()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active), Row("Тиша", SubscriptionViewState.Cancelled)];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        // Both halves in one assertion on purpose: "no key on the cancelled row" passes for every reason
        // a key could be absent, including a page that renders none at all.
        Assert.Equal(2, cut.FindAll(".sb-row-item").Count);
        Assert.Single(cut.FindAll("button.sb-act"));
    }

    /// <summary>
    /// The comped set is what an operator comes here for, and the REASON is what makes the row an audit
    /// record rather than a number.
    /// </summary>
    [Fact]
    public void DiscountedRowsComeFirst_AndCarryTheirReason()
    {
        _client.Rows =
        [
            Row("Аврора", SubscriptionViewState.Active),
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement"),
        ];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        var rows = cut.FindAll(".sb-row-item");
        Assert.Contains("Сінтез", rows[0].TextContent);
        Assert.Contains("partner agreement", rows[0].TextContent);
        Assert.Contains("Аврора", rows[1].TextContent);
    }

    [Fact]
    public void RowWithNoResolvableSubject_SaysSo_AndNeverShowsARawGuid()
    {
        var subjectId = Guid.NewGuid();
        _client.Rows = [Row(null, SubscriptionViewState.Active) with { SubjectId = subjectId }];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.Contains("deleted subject", cut.Markup, StringComparison.OrdinalIgnoreCase);
        // The row is still shown — a comp nobody can see is a cost nobody can stop — but the id never
        // reaches the screen (page-canon §8).
        Assert.Single(cut.FindAll(".sb-row-item"));
        Assert.DoesNotContain(subjectId.ToString(), cut.Markup);
    }

    /// <summary>
    /// An empty «Періодів» is the indefinite comp — it must reach the command as <c>null</c>, not as a
    /// zero (<c>SubscriptionDiscount.Create</c> refuses <c>&lt;= 0</c>).
    /// </summary>
    [Fact]
    public void GrantingWithNoPeriodCount_SendsNull_AndCarriesTheSubjectVerbatim()
    {
        var subjectId = Guid.NewGuid();
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active) with { SubjectId = subjectId }];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();

        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Type(cut, "Reason", "related party");
        cut.FindAll("button.sb-key-primary")[0].Click();

        cut.WaitForAssertion(() => Assert.Single(_client.Granted));
        var granted = _client.Granted[0];
        Assert.Equal(SubscriptionSubjectKind.Studio, granted.Kind);
        Assert.Equal(subjectId, granted.SubjectId);
        // Prefilled 100 — the comp is the case this surface exists for.
        Assert.Equal(100, granted.PercentOff);
        Assert.Equal("related party", granted.Reason);
        Assert.Null(granted.ValidForPeriods);
    }

    /// <summary>
    /// <c>GrantDiscount</c> REPLACES; the form says so rather than letting the operator read it as an add.
    /// </summary>
    [Fact]
    public void GrantForm_SaysItReplaces_OnlyWhenTheRowAlreadyHasADiscount()
    {
        _client.Rows =
        [
            Row("Сінтез", SubscriptionViewState.Active, percentOff: 50, reason: "promo"),
            Row("Аврора", SubscriptionViewState.Active),
        ];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));

        cut.FindAll("button.sb-act")[0].Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Assert.Contains("Replaces", cut.Markup, StringComparison.OrdinalIgnoreCase);

        cut.Find("button.sb-key").Click();
        cut.FindAll("button.sb-act")[1].Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        Assert.DoesNotContain("Replaces", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A non-numeric percent is the one refusal the page owes itself — the command takes an <c>int</c>,
    /// so the aggregate never sees it. Nothing may be sent on that path.
    /// </summary>
    [Fact]
    public void ANonNumericPercent_IsRefusedByThePage_AndSendsNothing()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));

        Type(cut, "Percent", "abc");
        Type(cut, "Reason", "related party");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Empty(_client.Granted);
    }

    /// <summary>
    /// A refusal from the aggregate keeps what was typed: an operator fixing a percent must not have to
    /// retype the reason (page-canon §8 — mutation failure).
    /// </summary>
    [Fact]
    public void ADomainRefusal_IsShown_AndTheFormKeepsWhatWasTyped()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];
        _client.GrantResult = SubscriptionDiscountResult.Fail("platform.subscription.discount_reason_required");

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));

        Type(cut, "Percent", "40");
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.Contains("sb-form", cut.Markup);
        Assert.Equal("40", Field(cut, "Percent").GetAttribute("value"));
    }

    /// <summary>
    /// The security boundary: a studio Host is refused, and — the half that matters — no subject
    /// identity is read at all. An empty page would satisfy a naive "no rows" check.
    /// </summary>
    [Fact]
    public void Host_IsRefused_AndTheLedgerIsNeverEvenFetched()
    {
        Services.AddSingleton<IPlatformAdminGate>(new DenyPlatformAdminGate());
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active, percentOff: 100, reason: "partner agreement")];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-state", cut.Markup));
        Assert.Empty(cut.FindAll(".sb-row-item"));
        Assert.DoesNotContain("Сінтез", cut.Markup);
        // The gate runs before the data call, not merely before the render — so nothing was read.
        Assert.Equal(0, _client.ListCalls);
    }

    [Fact]
    public void EmptyLedger_ReadsAsTheGoodState_NotAnError()
    {
        _client.Rows = [];

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-state", cut.Markup));
        Assert.Empty(cut.FindAll(".sb-row-item"));
        Assert.DoesNotContain("flow-inline-message-error", cut.Markup);
    }

    /// <summary>
    /// A failed read leaves the list empty too, so the empty state must not claim there are no
    /// subscriptions — that is a false statement made to the one person who would act on it (spec →
    /// Required states lists empty and error as two states).
    /// </summary>
    [Fact]
    public void AFailedLoad_ShowsTheError_AndNotTheEmptyGoodState()
    {
        _client.ListThrows = true;

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        Assert.DoesNotContain("No subscriptions yet", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The 200-row bound drops the oldest-STARTED subscriptions — where a long-standing partner comp
    /// lives. Reporting the truncated count as the total would hide exactly the row this page exists for.
    /// </summary>
    [Fact]
    public void ATruncatedLedger_SaysSo_InsteadOfReportingTheCutCountAsTheTotal()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];
        _client.Truncated = true;

        var cut = RenderLedger();

        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        Assert.Contains("there are more", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A refusal painted at the top of a 200-row ledger is a refusal the operator never sees — the form
    /// simply appears to do nothing. It belongs inside the form they are typing in.
    /// </summary>
    [Fact]
    public void ARefusal_IsRenderedInsideTheForm_NotAtTheTopOfThePage()
    {
        _client.Rows = [Row("Сінтез", SubscriptionViewState.Active)];
        _client.GrantResult = SubscriptionDiscountResult.Fail("platform.subscription.discount_reason_required");

        var cut = RenderLedger();
        cut.WaitForAssertion(() => Assert.Contains("sb-row", cut.Markup));
        cut.Find("button.sb-act").Click();
        cut.WaitForAssertion(() => Assert.Contains("sb-form", cut.Markup));
        cut.Find("button.sb-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
        var error = cut.Find(".flow-inline-message-error");
        Assert.NotNull(error.Closest(".sb-form"));
    }

    private static void Type(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string labelFragment, string value) =>
        Field(cut, labelFragment).Input(value);

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string labelFragment) =>
        cut.FindAll(".sb-fld")
            .First(el => el.TextContent.Contains(labelFragment, StringComparison.OrdinalIgnoreCase))
            .QuerySelector("input")!;

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderLedger() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<SubscriptionsPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com")], "test"))));

    private static SubscriptionLedgerRow Row(
        string? label, SubscriptionViewState state, int? percentOff = null, string? reason = null) =>
        new(SubscriptionSubjectKind.Studio, Guid.NewGuid(), label, state,
            null, DateTimeOffset.UtcNow.AddDays(20), null, percentOff, reason, null);

    private sealed class AllowPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(true);
    }

    private sealed class DenyPlatformAdminGate : IPlatformAdminGate
    {
        public Task<bool> IsPlatformAdminAsync(Task<AuthenticationState>? authenticationStateTask)
            => Task.FromResult(false);
    }

    private sealed class FakeSubscriptionAdminClient : ISubscriptionAdminClient
    {
        public IReadOnlyList<SubscriptionLedgerRow> Rows { get; set; } = [];
        public bool Truncated { get; set; }
        public bool ListThrows { get; set; }
        public int ListCalls { get; private set; }
        public List<(SubscriptionSubjectKind Kind, Guid SubjectId, int PercentOff, string Reason, int? ValidForPeriods)> Granted { get; } = [];
        public SubscriptionDiscountResult GrantResult { get; set; } = SubscriptionDiscountResult.Ok();

        public Task<SubscriptionLedgerView> ListAsync(CancellationToken cancellationToken)
        {
            ListCalls++;
            if (ListThrows)
                throw new InvalidOperationException("the ledger could not be read");
            return Task.FromResult(new SubscriptionLedgerView(Rows, Truncated));
        }

        public Task<SubscriptionDiscountResult> GrantDiscountAsync(
            SubscriptionSubjectKind subjectKind, Guid subjectId, int percentOff, string reason,
            int? validForPeriods, CancellationToken cancellationToken)
        {
            Granted.Add((subjectKind, subjectId, percentOff, reason, validForPeriods));
            return Task.FromResult(GrantResult);
        }
    }
}
