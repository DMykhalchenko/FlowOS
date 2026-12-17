// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Components.Pages.Platform.Metrics;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// The metrics page (#5990), against its canon spec (<c>docs/ui/pages/platform/metrics/spec.md</c>). The
/// assertions here are the ones a screenshot cannot make: a below-Support caller is refused before any
/// section is fetched, a section that could not be computed is never drawn as a zero, and the funnel
/// section's own «forbidden» state reads differently from its «unknown» one.
/// </summary>
public sealed class MetricsPageTests : FlowOSTestContext
{
    private readonly FakeMetricsAdminClient _client = new();
    private readonly FakeWeekClient _week = new();
    private readonly FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate _gate = NSubstitute.Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();

    public MetricsPageTests()
    {
        Services.AddSingleton<IMetricsAdminClient>(_client);
        Services.AddSingleton<IPlatformWeekClient>(_week);
        Services.AddSingleton(_gate);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, admin: true));
    }

    [Fact]
    public void BelowSupport_IsRefused_AndNoSectionIsEverFetched()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false, admin: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("mt-state", cut.Markup));
        Assert.Empty(cut.FindAll(".mt-row"));
        Assert.Equal(0, _client.StudioCalls);
        Assert.Equal(0, _client.FunnelCalls);
    }

    [Fact]
    public void ASupportCaller_SeesEverySectionExceptTheFunnel()
    {
        _client.Funnel = MetricSection<PaymentFunnelCounts>.Forbidden();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("mt-row", cut.Markup));
        Assert.Contains("Visible to platform administrators only.", cut.Markup);
        // 3 tenant statuses + 5 subscription statuses + 1 signups row — the funnel's 4 never render.
        Assert.Equal(9, cut.FindAll(".mt-row").Count);
        Assert.Empty(cut.FindAll(".mt-retry")); // Forbidden is not Unknown: no Retry offered for it
    }

    [Fact]
    public void WithTheFlagOff_NeitherByCityNorSmsIsFetchedOrDrawn()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("mt-row", cut.Markup));
        Assert.Empty(cut.FindAll("[data-testid=bycity]"));
        Assert.DoesNotContain("By city", cut.Markup);
        Assert.Equal(0, _client.ByCityCalls);
        Assert.Equal(0, _week.SmsCalls);
    }

    [Fact]
    public void WithTheFlagOn_TheCityTableDrawsItsRows_AndSaysHowItCounts()
    {
        _gate.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformMetricsByCity).Returns(true);
        _client.ByCity = MetricSection<IReadOnlyList<CityMetricsRow>>.Ok(
            [new CityMetricsRow("kyiv", "Київ", 54, 1860, 24), new CityMetricsRow(null, null, 8, 180, 2)], new DateTimeOffset(2026, 12, 1, 11, 0, 0, TimeSpan.Zero));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=bycity-row]").Count));
        Assert.Equal("kyiv", cut.FindAll("[data-testid=bycity-row]")[0].GetAttribute("data-city"));
        Assert.Contains("Київ", cut.Markup);
        Assert.Contains("Other cities", cut.Find("[data-testid=bycity-row][data-city=other]").TextContent);
        Assert.Contains("How we count", cut.Find("[data-testid=bycity-how]").TextContent);
        Assert.Contains("How we count", cut.Find("[data-testid=sms-how]").TextContent);
    }

    [Fact]
    public void WithTheFlagOn_AFailedCityReadIsUnknownWithItsOwnRetry_NotAnEmptyTable()
    {
        _gate.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformMetricsByCity).Returns(true);
        _client.ByCity = MetricSection<IReadOnlyList<CityMetricsRow>>.Unknown();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mt-unknown")));
        Assert.Empty(cut.FindAll("[data-testid=bycity]"));
        Assert.Empty(cut.FindAll("[data-testid=bycity-empty]"));
        var before = _client.ByCityCalls;
        cut.Find(".mt-unknown .mt-retry").Click();
        Assert.Equal(before + 1, _client.ByCityCalls);
    }

    [Fact]
    public void WithTheFlagOn_AnUnknownSmsFigureIsNeverAZero()
    {
        _gate.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformMetricsByCity).Returns(true);
        _week.Sms = new OperabilitySection<WeeklySmsFigure>(false, null);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mt-unknown")));
        Assert.Empty(cut.FindAll("[data-testid=sms-how]"));
    }

    [Fact]
    public void KnownStudioCounts_RenderTheirRows()
    {
        _client.Studios = MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Ok(
            new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 12, [TenantStatus.Suspended] = 3 });

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("mt-row", cut.Markup));
        Assert.Contains("12", cut.Markup);
        Assert.Contains("3", cut.Markup);
    }

    /// <summary>Unknown is not zero — a failed section shows its own row with a Retry, never a fabricated 0.</summary>
    [Fact]
    public void AFailedSection_ShowsUnknownAndRetry_NeverAZero()
    {
        _client.Studios = MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Unknown();

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("mt-unknown", cut.Markup));
        Assert.Contains("Unknown", cut.Markup);
        Assert.NotEmpty(cut.FindAll("button.mt-retry"));
    }

    [Fact]
    public void RetryButton_RefetchesOnlyItsOwnSection()
    {
        _client.Studios = MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Unknown();
        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Contains("mt-unknown", cut.Markup));
        var callsBeforeRetry = _client.SubscriptionCalls;

        _client.Studios = MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Ok(new Dictionary<TenantStatus, int> { [TenantStatus.Active] = 1 });
        cut.Find("button.mt-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("mt-row", cut.Markup));
        Assert.Equal(callsBeforeRetry, _client.SubscriptionCalls); // the other section was not re-fetched
        Assert.Equal(2, _client.StudioCalls); // initial load + retry
    }

    private static FirstTouchSources Sources() => new(
        [new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 19), new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 2)],
        [
            new FirstTouchSourceRow(FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel.Organic, [2, 3, 5, 8]),
            new FirstTouchSourceRow(FlowOS.BuildingBlocks.Domain.Attribution.AttributionChannel.Direct, [4, 1, 1, 2]),
            new FirstTouchSourceRow(null, [0, 1, 0, 1]),
        ]);

    // D52-V3 (#9981 b, board PlatformMetricsAcquisition): the first source is selected, its four weeks beside it; another row selects another. Without sources it says so, and a failed read is unknown with a Retry, not a row of zeros.
    [Fact]
    public void TheSourcesTable_ListsTheChannels_SelectsTheFirst_AndAnotherRowChangesTheDetail()
    {
        _client.Sources = MetricSection<FirstTouchSources>.Ok(Sources());

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll("[data-testid=source-row]").Count));

        Assert.Contains("Search", cut.Find("[data-testid=source-detail]").TextContent);
        Assert.Equal("18", cut.Find("[data-testid=source-total]").TextContent.Trim());
        Assert.Equal(4, cut.FindAll("[data-testid=source-detail] rect.mt-bar").Count);
        Assert.Equal("true", cut.Find("[data-source=Organic]").GetAttribute("aria-pressed"));

        cut.Find("[data-source=Direct]").Click();

        Assert.Contains("Direct link", cut.Find("[data-testid=source-detail]").TextContent);
        Assert.Equal("8", cut.Find("[data-testid=source-total]").TextContent.Trim());
        Assert.Equal("false", cut.Find("[data-source=Organic]").GetAttribute("aria-pressed"));
        // The columns that do not exist are not drawn: a row is a name and a count — no visits, no sign-ins.
        Assert.Equal(6, cut.FindAll("[data-testid=source-row] > span").Count);
    }

    [Fact]
    public void TheSourcesTable_SaysSoWhenThereAreNoBookings_AndAFailedReadIsUnknownNotZero()
    {
        _client.Sources = MetricSection<FirstTouchSources>.Ok(new FirstTouchSources([], []));
        var empty = RenderPage();
        empty.WaitForAssertion(() => Assert.NotEmpty(empty.FindAll("[data-testid=sources-empty]")));
        Assert.Empty(empty.FindAll("[data-testid=source-row]"));

        _client.Sources = MetricSection<FirstTouchSources>.Unknown();
        var failed = RenderPage();
        failed.WaitForAssertion(() => Assert.NotEmpty(failed.FindAll("button.mt-retry")));
        Assert.Empty(failed.FindAll("[data-testid=source-row]"));
    }

    // #11814 (board PlatformMetricsActivation): a row per sign-up week, the last week whose last step is known selected; a step whose period has not passed reads «too early», never 0.
    [Fact]
    public void TheActivationTable_ShowsAWeekPerRow_PicksAnotherWeek_AndATooEarlyStepIsNotZero()
    {
        _client.Activation = MetricSection<TeacherActivation>.Ok(new TeacherActivation(
        [
            new TeacherActivationRow(new DateOnly(2026, 11, 9), false, 38, 30, 19, 12, 9),
            new TeacherActivationRow(new DateOnly(2026, 12, 7), false, 52, 41, null, null, null),
        ], DateTimeOffset.UnixEpoch));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=activation-row]").Count));

        Assert.Equal("38", cut.Find("[data-testid=activation-registered]").TextContent.Trim());
        Assert.Equal("9 · 24 %", cut.FindAll("[data-testid=activation-row]")[0].QuerySelectorAll("td")[4].TextContent.Trim());
        Assert.Equal(4, cut.FindAll("[data-testid=activation-detail] rect.mt-bar").Count);

        cut.FindAll("[data-testid=activation-row] button")[1].Click();

        Assert.Equal("52", cut.Find("[data-testid=activation-registered]").TextContent.Trim());
        var tooEarly = cut.FindAll("[data-testid=activation-row]")[1].QuerySelectorAll("td");
        Assert.Equal("41 · 79 %", tooEarly[1].TextContent.Trim());
        Assert.Equal("too early", tooEarly[2].TextContent.Trim());
        Assert.Equal("too early", tooEarly[4].TextContent.Trim());
        Assert.Single(cut.FindAll("[data-testid=activation-detail] rect.mt-bar"));
        Assert.Contains("Sums only", cut.Find("[data-testid=activation-note]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void TheActivationTable_SaysSoWhenNoWeekHasThree_AndAFailedReadIsUnknownNotZero()
    {
        _client.Activation = MetricSection<TeacherActivation>.Ok(new TeacherActivation([], DateTimeOffset.UnixEpoch));
        var empty = RenderPage();
        empty.WaitForAssertion(() => Assert.NotEmpty(empty.FindAll("[data-testid=activation-empty]")));
        Assert.Empty(empty.FindAll("[data-testid=activation-row]"));

        _client.Activation = MetricSection<TeacherActivation>.Unknown();
        var failed = RenderPage();
        failed.WaitForAssertion(() => Assert.NotEmpty(failed.FindAll("button.mt-retry")));
        Assert.Empty(failed.FindAll("[data-testid=activation-row]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<MetricsPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "danylo@example.com")], "test"))));

    private sealed class StubRoles(bool support, bool admin) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(admin);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(admin);
    }

    private sealed class FakeMetricsAdminClient : IMetricsAdminClient
    {
        public MetricSection<IReadOnlyDictionary<TenantStatus, int>> Studios { get; set; } =
            MetricSection<IReadOnlyDictionary<TenantStatus, int>>.Ok(new Dictionary<TenantStatus, int>());
        public MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>> Subscriptions { get; set; } =
            MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>>.Ok(new Dictionary<SubscriptionStatus, int>());
        public MetricSection<long> Signups { get; set; } = MetricSection<long>.Ok(0, DateTimeOffset.UtcNow);
        public MetricSection<PaymentFunnelCounts> Funnel { get; set; } =
            MetricSection<PaymentFunnelCounts>.Ok(new PaymentFunnelCounts(0, 0, 0, 0), DateTimeOffset.UtcNow);

        public MetricSection<FirstTouchSources> Sources { get; set; } = MetricSection<FirstTouchSources>.Ok(new FirstTouchSources([], []));

        public Task<MetricSection<FirstTouchSources>> GetFirstTouchBookingsAsync(CancellationToken cancellationToken) => Task.FromResult(Sources);

        public MetricSection<IReadOnlyList<CityMetricsRow>> ByCity { get; set; } = MetricSection<IReadOnlyList<CityMetricsRow>>.Ok([]);

        public int ByCityCalls { get; private set; }

        public Task<MetricSection<IReadOnlyList<CityMetricsRow>>> GetByCityAsync(CancellationToken cancellationToken)
        {
            ByCityCalls++;
            return Task.FromResult(ByCity);
        }

        public MetricSection<TeacherActivation> Activation { get; set; } = MetricSection<TeacherActivation>.Ok(new TeacherActivation([], DateTimeOffset.UnixEpoch));

        public Task<MetricSection<TeacherActivation>> GetTeacherActivationAsync(CancellationToken cancellationToken) => Task.FromResult(Activation);

        public int StudioCalls { get; private set; }
        public int SubscriptionCalls { get; private set; }
        public int FunnelCalls { get; private set; }

        public Task<MetricSection<IReadOnlyDictionary<TenantStatus, int>>> GetStudioCountsAsync(CancellationToken cancellationToken)
        {
            StudioCalls++;
            return Task.FromResult(Studios);
        }

        public Task<MetricSection<IReadOnlyDictionary<SubscriptionStatus, int>>> GetSubscriptionCountsAsync(CancellationToken cancellationToken)
        {
            SubscriptionCalls++;
            return Task.FromResult(Subscriptions);
        }

        public Task<MetricSection<long>> GetSignupsAsync(CancellationToken cancellationToken) => Task.FromResult(Signups);

        public Task<MetricSection<PaymentFunnelCounts>> GetPaymentFunnelAsync(ClaimsPrincipal caller, CancellationToken cancellationToken)
        {
            FunnelCalls++;
            return Task.FromResult(Funnel);
        }
    }

    private sealed class FakeWeekClient : IPlatformWeekClient
    {
        public OperabilitySection<WeeklySmsFigure> Sms { get; set; } = new(true, new WeeklySmsFigure(FlowOS.Modules.Platform.Application.PlatformAdmin.SmsSpendEstimate.From(120, 0.8m)));

        public int SmsCalls { get; private set; }

        public Task<OperabilitySection<WeeklySmsFigure>> GetSmsAsync(CancellationToken cancellationToken)
        {
            SmsCalls++;
            return Task.FromResult(Sms);
        }

        public Task<OperabilitySection<int>> GetActiveSpacesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OperabilitySection<WeeklyBookings>> GetBookingsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OperabilitySection<WeeklyNewAccounts>> GetNewAccountsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OperabilitySection<int>> GetTelegramCodesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<OperabilitySection<WeeklyDelivery>> GetDeliveryAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
