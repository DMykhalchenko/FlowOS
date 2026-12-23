// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Web.Components.Pages.Platform.Integrations;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The integrations/workers operability page (#5989), against its canon spec
/// (<c>docs/ui/pages/platform/integrations/spec.md</c>). The assertions here are the ones a screenshot
/// cannot make: a below-Support caller is refused before any section is fetched, an empty failures list
/// renders the good state rather than nothing, a stale worker is conveyed by dot AND text, and a failed
/// section shows Unknown with a Retry that refetches only its own section.
/// </summary>
public sealed class IntegrationsOperabilityPageTests : FlowOSTestContext
{
    private static readonly Guid OperatorId = Guid.Parse("8d1c4f0a-2b6e-4c3d-9e7f-1a2b3c4d5e6f");
    private static readonly DateTimeOffset Anchor = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeIntegrationsAdminClient _client = new();
    private readonly FakeProvidersClient _providers = new();

    public IntegrationsOperabilityPageTests()
    {
        Services.AddSingleton<IPlatformIntegrationsAdminClient>(_client);
        Services.AddSingleton<IPlatformProvidersClient>(_providers);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true));
    }

    [Fact]
    public void BelowSupport_IsRefused_AndNoSectionIsEverFetched()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-state", cut.Markup));
        Assert.Equal(0, _client.FailuresCalls);
        Assert.Equal(0, _client.WorkersCalls);
    }

    [Fact]
    public void NoFailures_ShowsTheEmptyState_NotNothing()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-empty", cut.Markup));
    }

    [Fact]
    public void KnownFailures_GroupByStudio_AndRenderProviderAndCode()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok(
        [
            new IntegrationFailureView(Guid.NewGuid(), "Йога-простір", ExternalProvider.Google, "token_refresh_failed", 9, DateTimeOffset.UtcNow),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-row", cut.Markup));
        Assert.Contains("Йога-простір", cut.Markup);
        Assert.Contains("token_refresh_failed", cut.Markup);
        Assert.Contains("9", cut.Markup);
    }

    [Fact]
    public void AStudioWhoseNameDidNotResolve_IsNamedAsSuchWithAShortId_NeverTheWholeGuid()
    {
        var tenantId = Guid.Parse("3f2a9c10-7b44-4e0d-9a51-0c6d2e8b1f77");
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok(
        [
            new IntegrationFailureView(tenantId, null, ExternalProvider.Google, "token_refresh_failed", 4, new DateTimeOffset(2026, 11, 18, 9, 0, 0, TimeSpan.Zero)),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Studio name unavailable · 3f2a…", cut.Find(".ig-sub-group").TextContent.Trim()));
        Assert.DoesNotContain("3f2a9c10", cut.Markup);
        Assert.Contains("token_refresh_failed", cut.Markup);
    }

    [Fact]
    public void AFailedFailuresSection_ShowsUnknownAndRetry_NeverAZeroOrEmpty()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Unknown();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-unknown", cut.Markup));
        Assert.DoesNotContain("ig-empty", cut.Markup);
        Assert.NotEmpty(cut.FindAll("button.ig-retry"));
    }

    [Fact]
    public void RetryButton_RefetchesOnlyItsOwnSection()
    {
        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Unknown();
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("ig-unknown", cut.Markup));
        var workersCallsBeforeRetry = _client.WorkersCalls;

        _client.Failures = OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok([]);
        cut.Find("button.ig-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("ig-empty", cut.Markup));
        Assert.Equal(workersCallsBeforeRetry, _client.WorkersCalls); // the other section was not re-fetched
        Assert.Equal(2, _client.FailuresCalls); // initial load + retry
    }

    [Fact]
    public void StaleWorker_IsConveyedByDotAndText_NeverColourAlone()
    {
        _client.Workers = OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok(
        [
            new WorkerHeartbeatView("CalendarSyncRetryWorker", DateTimeOffset.UtcNow.AddMinutes(-10), null, TimeSpan.FromMinutes(10), true, "google.rate_limited"),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-dot stale", cut.Markup));
        Assert.Contains("CalendarSyncRetryWorker", cut.Markup);
        Assert.Contains("google.rate_limited", cut.Markup);
    }

    [Fact]
    public void ActiveWorker_ShowsTheActiveDotAndText()
    {
        _client.Workers = OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok(
        [
            new WorkerHeartbeatView("OutboxDrainWorker", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5), false, null),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-dot ok", cut.Markup));
        Assert.DoesNotContain("ig-dot stale", cut.Markup);
    }

    [Fact]
    public void TheProviderTable_HasTheSixServicesInTheBoardsOrder_WithStateAndFailures()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));
        var names = cut.FindAll("tr.ig-prow .ig-pick b").Select(b => b.TextContent.Trim()).ToList();
        Assert.Equal(["monobank", "LiqPay", "SMS provider", "Telegram bot", "Google", "Facebook"], names);
        var telegram = cut.FindAll("tr.ig-prow")[3];
        Assert.Contains("ig-state-failing", telegram.InnerHtml);
        Assert.Equal("2", telegram.QuerySelectorAll("td")[3].TextContent.Trim());
        var sms = cut.FindAll("tr.ig-prow")[2];
        Assert.Equal("—", sms.QuerySelectorAll("td")[3].TextContent.Trim()); // SMS failures are not recorded: a dash, never 0
        Assert.Contains("ig-state-notverified", cut.FindAll("tr.ig-prow")[5].InnerHtml);
    }

    [Fact]
    public void ARowWhoseActivityIsUnknown_SaysUnknown_NeverWorks()
    {
        _providers.Rows[0] = _providers.Rows[0] with { ActivityKnown = false, LastEventAtUtc = null, FailuresIn24h = null };

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-state-unknown", cut.FindAll("tr.ig-prow")[0].InnerHtml));
        Assert.DoesNotContain("ig-state-working", cut.FindAll("tr.ig-prow")[0].InnerHtml);
    }

    [Fact]
    public void AnUnknownProviderTable_ShowsRetry_AndTheOtherSectionsStillRender()
    {
        _providers.Section = OperabilitySection<IReadOnlyList<PlatformProviderView>>.Unknown();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("ig-unknown", cut.Markup));
        Assert.Empty(cut.FindAll("tr.ig-prow"));
        Assert.Contains("ig-empty", cut.Markup); // the failures section, fetched on its own
    }

    [Fact]
    public void TheCardOfAnUnverifiedProvider_SaysSo_AndAnOperatorMarksItWithAReason()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[5].Click();

        cut.WaitForAssertion(() => Assert.Contains("not yet — no space shows the button", cut.Markup));
        Assert.Contains("enabled in 3", cut.Markup);
        var act = cut.Find("button.ig-act-flag");
        Assert.Equal("Mark verified", act.TextContent.Trim());
        Assert.False(act.HasAttribute("disabled"));
        act.Click(); // D45-V3: no reason yet — nothing is sent, the error stands under the field
        Assert.Empty(_providers.Marked);
        Assert.Single(cut.FindAll(".ffe"));
        Assert.Equal("true", cut.Find("#ig-reason-in").GetAttribute("aria-invalid"));

        cut.Find("#ig-reason-in").Input("Meta approved the app review, #4520");
        cut.Find("button.ig-act-flag").Click();

        cut.WaitForAssertion(() => Assert.Single(_providers.Marked));
        Assert.Equal((SignInProviderKind.Facebook, "Meta approved the app review, #4520", OperatorId),
            (_providers.Marked[0].Provider, _providers.Marked[0].Reason, _providers.Marked[0].Operator.Actor.Value));
        Assert.Equal(2, _providers.Calls); // the table is read again after the change
    }

    [Fact]
    public void TheCardOfAVerifiedProvider_OffersToWithdraw_AndShowsARefusalInWords()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        _providers.Result = SignInVerificationResult.Fail(SignInProviderErrors.ConcurrentChange);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[4].Click();
        cut.Find("#ig-reason-in").Input("Google suspended the OAuth client");
        cut.Find("button.ig-act-flag").Click();

        cut.WaitForAssertion(() => Assert.Contains("Someone has just changed this flag", cut.Markup));
        Assert.Single(_providers.Withdrawn);
        Assert.Empty(_providers.Marked);
    }

    [Fact]
    public void ASupportCaller_ReadsTheCard_AndHasNoAction()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[5].Click();

        cut.WaitForAssertion(() => Assert.Contains("Verified by the platform", cut.Markup));
        Assert.Empty(cut.FindAll("button.ig-act"));
        Assert.Empty(cut.FindAll("#ig-reason-in"));
    }

    [Fact]
    public void ThePaymentProviderCard_HasNoSignInFacts_AndShowsTheKeyDateOnly()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("valid until", cut.Markup));
        Assert.DoesNotContain("Verified by the platform", cut.Markup);
        Assert.Contains("the secret is not shown", cut.Markup);
    }

    [Fact]
    public void TheRowView_CarriesNoKeyOrSecret_OnlyTheMembersItWasReviewedWith()
    {
        var members = typeof(PlatformProviderView).GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(
            ["ActivityKnown", "FailuresIn24h", "KeyExpiresOn", "LastEventAtUtc", "Provider", "SignIn", "State"],
            members);
    }

    // Layer 4 (owner 2026-12-11): «Перевірити зʼєднання» for monobank, SMS and the Telegram bot only, an operator's key, its answer in words.
    [Fact]
    public void AnOperator_ChecksTheTelegramBot_AndReadsTheAnswerInTheCard()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        _providers.Check = new ConnectionCheckResult(ConnectionCheckOutcome.Failing);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[3].Click();
        var check = cut.Find("button.ig-act-check");
        Assert.Equal("Check connection", check.TextContent.Trim());
        Assert.Single(cut.FindAll("button.ig-act-flag"));
        check.Click();

        cut.WaitForAssertion(() => Assert.Contains("The service answered with a problem", cut.Find("p[role=status]").TextContent));
        Assert.Equal([ConnectionCheckTarget.Telegram], _providers.Checked);
        Assert.Equal(2, _providers.Calls); // the table is read again after a check
    }

    [Fact]
    public void ACheckOfTheSmsProvider_NamesItsBalance()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        _providers.Check = new ConnectionCheckResult(ConnectionCheckOutcome.Ok, 812.37m);
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[2].Click();
        Assert.Empty(cut.FindAll("button.ig-act-flag"));
        cut.Find("button.ig-act-check").Click();

        cut.WaitForAssertion(() => Assert.Equal("The connection works · balance 812.37 ₴", cut.Find("p[role=status]").TextContent.Trim()));
        Assert.Contains("flow-inline-message-success", cut.Find("p[role=status]").ClassName);
    }

    [Fact]
    public void ACheckThatCouldNotRun_SaysSomethingWentWrong()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        _providers.Check = null;
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[0].Click();
        cut.Find("button.ig-act-check").Click();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Find("p[role=status]").ClassName));
        Assert.Equal([ConnectionCheckTarget.Monobank], _providers.Checked);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(5)]
    public void LiqPayGoogleAndFacebook_HaveNoCheck(int row)
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, @operator: true));
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[row].Click();

        Assert.Empty(cut.FindAll("button.ig-act-check"));
    }

    [Fact]
    public void ASupportCaller_HasNoCheck()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[3].Click();

        Assert.Contains("Verified by the platform", cut.Markup);
        Assert.Empty(cut.FindAll("button.ig-act-check"));
    }

    [Fact]
    public void WhatIsNeeded_IsShownForFacebookOnly()
    {
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));

        cut.FindAll("button.ig-pick")[5].Click();
        cut.WaitForAssertion(() => Assert.Contains("Meta app review", cut.Markup));
        Assert.Contains("What is needed", cut.Markup);

        cut.FindAll("button.ig-pick")[3].Click();
        cut.WaitForAssertion(() => Assert.DoesNotContain("What is needed", cut.Markup));
    }

    [Theory]
    [InlineData(18, "balance ≈ 18 days")]
    [InlineData(null, "balance 280 ₴")]
    public void TheSmsRow_SaysItsRunway(int? days, string expected)
    {
        _providers.Runway.SetResult(new SmsRunway(280m, days));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.FindAll("tr.ig-prow")[2].TextContent));
    }

    [Fact]
    public void TheSmsRow_WithNoSmsKey_KeepsItsEventWord()
    {
        _providers.Runway.SetResult(SmsRunway.Unknown);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));
        Assert.DoesNotContain("balance", cut.FindAll("tr.ig-prow")[2].TextContent);
    }

    // #12605 (owner 2026-12-11): the table is drawn while the balance is still on its way; it never waits for it.
    [Fact]
    public void TheTable_IsDrawn_WhileTheBalanceIsOnItsWay()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(6, cut.FindAll("tr.ig-prow").Count));
        Assert.Equal(1, _providers.RunwayCalls);
        Assert.DoesNotContain("balance", cut.FindAll("tr.ig-prow")[2].TextContent);

        cut.InvokeAsync(() => _providers.Runway.SetResult(new SmsRunway(280m, 18)));

        cut.WaitForAssertion(() => Assert.Contains("balance ≈ 18 days", cut.FindAll("tr.ig-prow")[2].TextContent));
        Assert.Equal(1, _providers.RunwayCalls);
    }

    [Fact]
    public void TheSmsRow_SaysTheBalanceCouldNotBeRead_WhenItDidNotCome()
    {
        _providers.Runway.SetResult(SmsRunway.Unavailable);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("— · could not read the balance", cut.FindAll("tr.ig-prow")[2].TextContent));
        Assert.DoesNotContain("could not read", cut.FindAll("tr.ig-prow")[0].TextContent);
    }

    [Fact]
    public void EnvironmentLine_StatesTheEnvironmentByName()
    {
        var cut = RenderPage();

        // FlowOSTestContext registers a FakeHostEnvironment("Test") — see FlowOSTestContext.cs.
        cut.WaitForAssertion(() => Assert.Contains("Test", cut.Find(".ig-env").TextContent));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<IntegrationsOperabilityPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "danylo@example.com"), new Claim(ClaimTypes.NameIdentifier, OperatorId.ToString())], "test"))));

    private sealed class StubRoles(bool support, bool @operator = false) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(@operator);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(false);
    }

    private sealed class FakeProvidersClient : IPlatformProvidersClient
    {
        public List<PlatformProviderView> Rows { get; } =
        [
            new(PlatformProvider.Monobank, true, Anchor.AddMinutes(-2), 0, null, new DateOnly(2027, 3, 2)),
            new(PlatformProvider.LiqPay, true, Anchor.AddMinutes(-14), 0, null, null),
            new(PlatformProvider.Sms, true, Anchor, null, null, null),
            new(PlatformProvider.Telegram, true, Anchor.AddMinutes(-1), 2, new SignInProviderState(SignInProviderKind.Telegram, true, null, null), null),
            new(PlatformProvider.Google, true, Anchor.AddHours(-3), 0, new SignInProviderState(SignInProviderKind.Google, true, null, 120), null),
            new(PlatformProvider.Facebook, true, null, null, new SignInProviderState(SignInProviderKind.Facebook, false, null, 3), null),
        ];

        public OperabilitySection<IReadOnlyList<PlatformProviderView>>? Section { get; set; }

        public SignInVerificationResult Result { get; set; } = SignInVerificationResult.Ok;

        public int Calls { get; private set; }

        public List<(OperatorContext Operator, SignInProviderKind Provider, string Reason)> Marked { get; } = [];

        public List<(OperatorContext Operator, SignInProviderKind Provider, string Reason)> Withdrawn { get; } = [];

        public ConnectionCheckResult? Check { get; set; } = new(ConnectionCheckOutcome.Ok);

        public TaskCompletionSource<SmsRunway> Runway { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int RunwayCalls { get; private set; }

        public Task<SmsRunway> GetSmsRunwayAsync(OperatorContext @operator, CancellationToken cancellationToken)
        {
            RunwayCalls++;
            return Runway.Task;
        }

        public List<ConnectionCheckTarget> Checked { get; } = [];

        public Task<ConnectionCheckResult?> CheckConnectionAsync(OperatorContext @operator, ConnectionCheckTarget target, CancellationToken cancellationToken)
        {
            Checked.Add(target);
            return Task.FromResult(Check);
        }

        public Task<OperabilitySection<IReadOnlyList<PlatformProviderView>>> GetProvidersAsync(OperatorContext @operator, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Section ?? OperabilitySection<IReadOnlyList<PlatformProviderView>>.Ok(Rows.ToList()));
        }

        public Task<SignInVerificationResult> MarkVerifiedAsync(OperatorContext @operator, SignInProviderKind provider, string reason, CancellationToken cancellationToken)
        {
            Marked.Add((@operator, provider, reason));
            return Task.FromResult(Result);
        }

        public Task<SignInVerificationResult> WithdrawAsync(OperatorContext @operator, SignInProviderKind provider, string reason, CancellationToken cancellationToken)
        {
            Withdrawn.Add((@operator, provider, reason));
            return Task.FromResult(Result);
        }
    }

    private sealed class FakeIntegrationsAdminClient : IPlatformIntegrationsAdminClient
    {
        public OperabilitySection<IReadOnlyList<IntegrationFailureView>> Failures { get; set; } =
            OperabilitySection<IReadOnlyList<IntegrationFailureView>>.Ok([]);
        public OperabilitySection<IReadOnlyList<WorkerHeartbeatView>> Workers { get; set; } =
            OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>.Ok([]);

        public int FailuresCalls { get; private set; }
        public int WorkersCalls { get; private set; }

        public Task<OperabilitySection<IReadOnlyList<IntegrationFailureView>>> GetFailuresAsync(CancellationToken cancellationToken)
        {
            FailuresCalls++;
            return Task.FromResult(Failures);
        }

        public Task<OperabilitySection<IReadOnlyList<WorkerHeartbeatView>>> GetWorkerHeartbeatsAsync(CancellationToken cancellationToken)
        {
            WorkersCalls++;
            return Task.FromResult(Workers);
        }
    }
}
