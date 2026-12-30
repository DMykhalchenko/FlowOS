using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Gamification;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #6274 layer 2 — the sheet of a reward rule (boards RewardRuleNew, RewardRuleNewBadge, RewardRuleEdit): a NEW rule chooses what it counts and what it gives; an EXISTING one changes
// only the count, the points and the badge, and says that the rest cannot change (DEC-369).
public sealed class RewardRuleSheetTests : FlowOSTestContext
{
    private readonly IRewardRulesClient _rules = Substitute.For<IRewardRulesClient>();
    private readonly RewardOwner _owner = RewardOwner.Studio(new TenantId(Guid.NewGuid()));
    private int _saved;

    public RewardRuleSheetTests()
    {
        Services.AddSingleton(_rules);
        var sheetFocus = JSInterop.SetupModule($"./js/sheet-focus.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetFocus.SetupVoid("attach", _ => true).SetVoidResult();
        sheetFocus.SetupVoid("detach", _ => true).SetVoidResult();
        var sheetSwipe = JSInterop.SetupModule($"./js/sheet-swipe.js?v={FlowOS.Web.AssetVersion.Current}");
        sheetSwipe.SetupVoid("attach", _ => true).SetVoidResult();
        sheetSwipe.SetupVoid("detach", _ => true).SetVoidResult();
    }

    private IRenderedComponent<RewardRuleSheet> Render(RewardRuleDto? rule = null, RewardOwner? owner = null) =>
        Render<RewardRuleSheet>(p => p
            .Add(c => c.Owner, owner ?? _owner)
            .Add(c => c.Rule, rule)
            .Add(c => c.OnClose, () => { })
            .Add(c => c.OnSaved, () => { _saved++; }));

    private static RewardRuleDto Existing(RewardTrigger trigger, int threshold, RewardKind kind, int value, BadgeSpec? badge = null) =>
        new(Guid.NewGuid(), trigger, threshold, kind, value, badge, true, DateTimeOffset.UnixEpoch);

    [Fact]
    public void ANewAttendancesRule_IsCreatedWithTheCountAndThePointsTyped()
    {
        var cut = Render();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Visits").Click();
        cut.Find("button[aria-label=More]").Click();
        cut.Find("input[name=rewards-points]").Change("100");

        cut.Find("button.rrs-key").Click();

        cut.WaitForAssertion(() => _rules.Received(1).CreateAsync(_owner, RewardTrigger.Attendances, 11, RewardKind.Points, 100, null, Arg.Any<CancellationToken>()));
        Assert.Equal(1, _saved);
    }

    [Fact]
    public void ABadgeForAFinishedPlan_SaysItReplacesTheDefaultPoints()
    {
        var cut = Render();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Badge").Click();

        Assert.Single(cut.FindAll("[data-testid=rewards-plan-replaces]"));
        Assert.Equal(BadgeSpec.IconKeys.Count, cut.FindAll("[data-testid=rewards-icon]").Count);
    }

    [Fact]
    public void ABadgeForVisits_HasNoReplacesWarning()
    {
        var cut = Render();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Visits").Click();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Badge").Click();

        Assert.Empty(cut.FindAll("[data-testid=rewards-plan-replaces]"));
        Assert.Single(cut.FindAll("input[name=rewards-badge-name]"));
    }

    [Fact]
    public void AnExistingRule_KeepsWhatItCountsAndGives_AndSaysSo()
    {
        var cut = Render(Existing(RewardTrigger.Attendances, 10, RewardKind.Points, 50));

        Assert.Empty(cut.FindAll("[role=radiogroup]"));
        Assert.Single(cut.FindAll("[data-testid=rewards-frozen]"));
        Assert.Contains("For 10 visits", cut.Markup);
        Assert.Equal("50", cut.Find("input[name=rewards-points]").GetAttribute("value"));
    }

    [Theory]
    [InlineData("uk", RewardTrigger.Attendances, 1, "За 1 відвідування", "Учень отримує 1 бал.")]
    [InlineData("uk", RewardTrigger.Attendances, 2, "За 2 відвідування", "Учень отримує 2 бали.")]
    [InlineData("uk", RewardTrigger.Attendances, 11, "За 11 відвідувань", "Учень отримує 11 балів.")]
    [InlineData("uk", RewardTrigger.StreakWeeks, 21, "21 тиждень поспіль", "Учень отримує 21 бал.")]
    [InlineData("uk", RewardTrigger.StreakWeeks, 5, "5 тижнів поспіль", "Учень отримує 5 балів.")]
    [InlineData("en", RewardTrigger.StreakWeeks, 1, "1 week in a row", "The student gets 1 point.")]
    public void TheTitleAndTheSummary_DeclineTheirCounts(string culture, RewardTrigger trigger, int count, string title, string summary)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);

            var cut = Render(Existing(trigger, count, RewardKind.Points, count));

            Assert.Equal(title, cut.Find(".rrs-title").TextContent);
            Assert.Equal(summary, cut.Find(".rrs-sub").TextContent);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void SavingAnExistingRule_UpdatesItsCountAndPoints_NotItsKind()
    {
        var rule = Existing(RewardTrigger.Attendances, 10, RewardKind.Points, 50);
        var cut = Render(rule);
        cut.Find("button[aria-label=Less]").Click();
        cut.Find("input[name=rewards-points]").Change("75");

        cut.Find("button.rrs-key").Click();

        cut.WaitForAssertion(() => _rules.Received(1).UpdateAsync(_owner, rule.Id, 9, 75, null, Arg.Any<CancellationToken>()));
        _rules.DidNotReceiveWithAnyArgs().CreateAsync(default, default, default, default, default, default, default);
    }

    // #13818 (boards RewardRuleNewDiscount, RewardRuleEditDiscount)
    [Fact]
    public void ADiscountForVisits_IsCreatedWithThePercentTyped_AndSaysWhereItApplies()
    {
        var cut = Render();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Visits").Click();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Discount").Click();
        Assert.Equal("10", cut.Find("input[name=rewards-percent]").GetAttribute("value"));
        Assert.Contains("90 days", cut.Find("[data-testid=rewards-discount-note]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=rewards-plan-replaces]"));
        Assert.Empty(cut.FindAll("input[name=rewards-badge-name], input[name=rewards-points]"));
        cut.Find("input[name=rewards-percent]").Change("15");

        cut.Find("button.rrs-key").Click();

        cut.WaitForAssertion(() => _rules.Received(1).CreateAsync(_owner, RewardTrigger.Attendances, 10, RewardKind.Discount, 15, null, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ADiscountForAFinishedPlan_SaysItReplacesTheDefaultPoints()
    {
        var cut = Render();
        cut.FindAll("button").First(b => b.TextContent.Trim() == "Discount").Click();

        Assert.Contains("both points and a discount", cut.Find("[data-testid=rewards-plan-replaces]").TextContent);
    }

    [Fact]
    public void ATeacherWithNoStudio_IsOfferedPointsAndABadge_ButNoDiscount()
    {
        var cut = Render(owner: RewardOwner.Practitioner(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()));

        var offered = cut.FindAll("button").Select(b => b.TextContent.Trim()).ToList();
        Assert.Contains("Points", offered);
        Assert.Contains("Badge", offered);
        Assert.DoesNotContain("Discount", offered);
    }

    [Fact]
    public void AnExistingDiscountRule_ShowsAndSavesItsPercent_AndSaysWhatWasGivenStays()
    {
        var rule = Existing(RewardTrigger.Attendances, 10, RewardKind.Discount, 10);
        var cut = Render(rule);
        Assert.Contains("The student gets 10% off one class.", cut.Markup);
        Assert.Contains("already given stay", cut.Find("[data-testid=rewards-edit-note]").TextContent);
        cut.Find("input[name=rewards-percent]").Change("20");

        cut.Find("button.rrs-key").Click();

        cut.WaitForAssertion(() => _rules.Received(1).UpdateAsync(_owner, rule.Id, 10, 20, null, Arg.Any<CancellationToken>()));
    }

    [Fact]
    public void ARefusalOfTheDomain_IsShownInTheSheet_AndNothingIsReportedSaved()
    {
        _rules.CreateAsync(default, default, default, default, default, default, default).ReturnsForAnyArgs(
            Task.FromException(new InvalidOperationException("gamification.rule_limit_reached")));
        var cut = Render();

        cut.Find("button.rrs-key").Click();

        cut.WaitForAssertion(() => Assert.Contains("up to 20 active rules", cut.Find("[data-testid=rewards-error]").TextContent));
        Assert.Equal(0, _saved);
    }
}
