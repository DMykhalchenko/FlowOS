using System.Globalization;
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Admin.Gamification;
using FlowOS.Web.Gamification;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6274 layer 1 — «Нагороди» (board RewardRules): the owner's rules as «за що → що» rows behind Release.Gamification.OwnerRules; flag off keeps the redirect.
public sealed class GamificationPageTests : FlowOSTestContext
{
    private readonly IRewardRulesClient _rules = Substitute.For<IRewardRulesClient>();
    private readonly TenantId _tenantId = new(Guid.NewGuid());

    private readonly RewardRuleDto[] _ruleList =
    [
        new(Guid.NewGuid(), RewardTrigger.Attendances, 10, RewardKind.Points, 50, null, true, DateTimeOffset.UnixEpoch),
        new(Guid.NewGuid(), RewardTrigger.PlanCompleted, 1, RewardKind.Badge, 0, BadgeSpec.Create("Випускник", "achievement", null), false, DateTimeOffset.UnixEpoch),
    ];

    public GamificationPageTests()
    {
        Services.AddSingleton(_rules);
        var sheetFocus = JSInterop.SetupModule($"./js/sheet-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetFocus.SetupVoid("attach", _ => true).SetVoidResult();
        sheetFocus.SetupVoid("detach", _ => true).SetVoidResult();
        var sheetSwipe = JSInterop.SetupModule($"./js/sheet-swipe.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetSwipe.SetupVoid("attach", _ => true).SetVoidResult();
        sheetSwipe.SetupVoid("detach", _ => true).SetVoidResult();
        _rules.CountIssuedAsync(Arg.Any<RewardOwner>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(14);
        _rules.GetRulesAsync(Arg.Any<RewardOwner>(), Arg.Any<CancellationToken>()).Returns(_ruleList);
    }

    [Fact]
    public void FlagOn_ListsTheRulesOfTheOwner_WithTheirSwitchState()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=reward-rule]").Count));
        var rows = cut.FindAll("[data-testid=reward-rule]");
        Assert.Contains("For 10 visits", rows[0].TextContent);
        Assert.Contains("50 points", rows[0].TextContent);
        Assert.Equal("true", rows[0].QuerySelector("[role=switch]")!.GetAttribute("aria-checked"));
        Assert.Contains("Випускник", rows[1].TextContent);
        Assert.Equal("false", rows[1].QuerySelector("[role=switch]")!.GetAttribute("aria-checked"));
        _rules.Received(1).GetRulesAsync(Arg.Is<RewardOwner>(o => o.Kind == RewardOwnerKind.Studio && o.Id == _tenantId.Value), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FlagOn_ShowsWhatTheRulesGaveThisMonth()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("14", cut.Find("[data-testid=rewards-issued]").TextContent));
    }

    [Theory]
    [InlineData("uk", 1, "За 1 відвідування", "→ 1 бал", "1 тиждень поспіль")]
    [InlineData("uk", 2, "За 2 відвідування", "→ 2 бали", "2 тижні поспіль")]
    [InlineData("uk", 5, "За 5 відвідувань", "→ 5 балів", "5 тижнів поспіль")]
    [InlineData("uk", 11, "За 11 відвідувань", "→ 11 балів", "11 тижнів поспіль")]
    [InlineData("uk", 21, "За 21 відвідування", "→ 21 бал", "21 тиждень поспіль")]
    [InlineData("en", 1, "For 1 visit", "→ 1 point", "1 week in a row")]
    [InlineData("en", 21, "For 21 visits", "→ 21 points", "21 weeks in a row")]
    public void ARow_DeclinesItsCounts(string culture, int count, string visits, string points, string weeks)
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));
        _rules.GetRulesAsync(Arg.Any<RewardOwner>(), Arg.Any<CancellationToken>()).Returns(
        [
            new(Guid.NewGuid(), RewardTrigger.Attendances, count, RewardKind.Points, count, null, true, DateTimeOffset.UnixEpoch),
            new(Guid.NewGuid(), RewardTrigger.StreakWeeks, count, RewardKind.Points, count, null, true, DateTimeOffset.UnixEpoch),
        ]);
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            var cut = RenderPage();

            cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=reward-rule]").Count));
            var texts = cut.FindAll("[data-testid=reward-rule] *").Select(e => e.TextContent.Trim()).ToList();
            Assert.Contains(visits, texts);
            Assert.Contains(points, texts);
            Assert.Contains(weeks, texts);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void TheSwitchOfAnActiveRule_TurnsItOff_AndARuleThatIsOffCannotBeOpenedOrTurnedOn()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=reward-rule]").Count));

        var rows = cut.FindAll("[data-testid=reward-rule]");
        Assert.Single(cut.FindAll("[data-testid=reward-rule-open]"));
        Assert.Empty(rows[1].QuerySelectorAll("button"));
        rows[0].QuerySelector("[role=switch]")!.Click();

        cut.WaitForAssertion(() => _rules.Received(1).DeactivateAsync(Arg.Any<RewardOwner>(), _ruleList[0].Id, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void TheDockKeyNewRule_OpensTheSheetOfANewRule_AndARuleOpensItsOwn()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));

        var cut = RenderPage();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-testid=reward-rule]").Count));

        cut.InvokeAsync(Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>().Current!.Keys!.Single().OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Contains("New rule", cut.Find(".rrs-title").TextContent));

        cut.Find("[data-testid=reward-rule-open]").Click();
        cut.WaitForAssertion(() => Assert.Contains("For 10 visits", cut.Find(".rrs-title").TextContent));
    }

    [Fact]
    public void FlagOn_WithNoRules_SaysSo()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));
        _rules.GetRulesAsync(Arg.Any<RewardOwner>(), Arg.Any<CancellationToken>()).Returns([]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=rewards-empty]")));
        Assert.Empty(cut.FindAll("[data-testid=reward-rule]"));
    }

    [Fact]
    public void FlagOff_KeepsTheRedirect_AndReadsNothing()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate());

        var cut = RenderPage();

        Assert.Contains("/me/feed?group=", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
        Assert.Empty(cut.FindAll("[data-testid=reward-rule]"));
        _rules.DidNotReceiveWithAnyArgs().GetRulesAsync(default, default);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", _tenantId.Value.ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<GamificationPage>());
    }

    [Fact]
    public void TheChipOfTheSpace_ShowsItsLogo()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.GamificationOwnerRules));
        var settings = Substitute.For<FlowOS.Web.Admin.IStudioSettingsClient>();
        settings.GetAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Web.Admin.StudioSettingsDto("Простір Дихання", null, null, null, null, "Europe/Kyiv", false, false, LogoRef: "logo.abc"));
        Services.AddSingleton(settings);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.StartsWith("/media/logo.abc", cut.Find(".rwd-chip-mark img").GetAttribute("src"), StringComparison.Ordinal));
    }
}
