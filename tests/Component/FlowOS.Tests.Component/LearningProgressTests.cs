// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Gamification;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7358 (boards Learning, LearningBadges, DeskLearningBadges) — «Серія» and the row «Значки» of «Навчання», and the «Значки» sheet. Each
// element shows only when its data exists; the read is the signed-in person's own.
public sealed class LearningProgressTests : FlowOSTestContext
{
    // Friday 13 November 2026, noon in Kyiv; its week starts on Monday 9 November.
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Me = PlatformActorId.New();
    private static readonly RewardOwner Teacher = RewardOwner.Practitioner(PlatformActorId.New());

    private readonly IAttendedVisitRepository _visits = Substitute.For<IAttendedVisitRepository>();
    private readonly IRewardGrantRepository _grants = Substitute.For<IRewardGrantRepository>();
    private readonly IRewardRuleRepository _rules = Substitute.For<IRewardRuleRepository>();
    private readonly IStudentMembershipsClient _memberships = Substitute.For<IStudentMembershipsClient>();

    public LearningProgressTests()
    {
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(default, default).ReturnsForAnyArgs([]);
        var enrollments = Substitute.For<IEnrollmentClient>();
        enrollments.GetEnrollmentsForActorAsync(default, default).ReturnsForAnyArgs([]);
        _visits.GetLiveBySubjectAsync(default, default).ReturnsForAnyArgs([]);
        _grants.GetRuleBadgesAsync(default, default).ReturnsForAnyArgs([]);
        _rules.GetByOwnerAsync(default, default, default).ReturnsForAnyArgs([]);
        var zone = Substitute.For<IStreakTimeZone>();
        zone.Zone.Returns(TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv"));

        _memberships.GetMineAsync(default, default).ReturnsForAnyArgs([]);
        Services.AddSingleton(_memberships);

        var inner = new ServiceCollection();
        inner.AddSingleton(clients);
        inner.AddSingleton(enrollments);
        inner.AddSingleton(_visits);
        inner.AddSingleton(_grants);
        inner.AddSingleton(_rules);
        inner.AddSingleton(zone);
        inner.AddSingleton<TimeProvider>(new FixedTime(Now));
        inner.AddSingleton<GetAchievementsOverviewQueryHandler>();
        Services.AddSingleton(new PersonAchievementsOverviewReader(inner.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()));
    }

    private void VisitedWeeksAgo(params int[] weeksAgo) =>
        _visits.GetLiveBySubjectAsync(GamificationSubject.OfActor(Me), Arg.Any<CancellationToken>())
            .Returns([.. weeksAgo.Select(w => AttendedVisit.Record(Teacher, GamificationSubject.OfActor(Me), Guid.NewGuid(), Now.AddDays(-7 * w), Now))]);

    private RewardRule BadgeRule(string name, string icon)
    {
        var rule = RewardRule.Create(Teacher, RewardTrigger.Attendances, 5, RewardKind.Badge, 0, BadgeSpec.Create(name, icon, null), Now.AddDays(-30));
        return rule;
    }

    private IRenderedComponent<LearningProgress> RenderProgress(Action<AchievementsOverviewDto>? onOpen = null) =>
        Render<LearningProgress>(p => p
            .Add(c => c.ActorId, Me)
            .Add(c => c.OnOpenBadges, (AchievementsOverviewDto o) => onOpen?.Invoke(o)));

    private static StudentMembershipView Membership(string plan = "Безкоштовне заняття", int remaining = 1, bool current = true, bool paused = false, bool unlimited = false, string slug = "dihannya") =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Простір Дихання", plan, remaining, 1, unlimited, "Active", Now.AddDays(-10), new DateTimeOffset(2026, 10, 30, 0, 0, 0, TimeSpan.Zero),
            current, false, false, false, paused, false, slug);

    // D52-X45 (#6274, board Learning): «Нагороди» lists the free classes the student can use today, each with «Використати» to the space's schedule; no section when there is none.
    [Fact]
    public void AFreeClassTheStudentCanUse_IsARewardWithAKeyToTheSpacesSchedule()
    {
        _memberships.GetMineAsync(default, default).ReturnsForAnyArgs([Membership()]);

        var cut = RenderProgress();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-testid=learning-reward]")));
        Assert.Contains("A free class", cut.Find("[data-testid=learning-reward]").TextContent);
        Assert.Contains("Простір Дихання", cut.Find("[data-testid=learning-reward]").TextContent);
        Assert.Equal("/s/dihannya/classes", cut.Find("[data-testid=learning-reward-use]").GetAttribute("href"));
    }

    [Fact]
    public void WhatIsNotAnUsableFreeClass_IsNotAReward_AndNoRewardsMeansNoSection()
    {
        _memberships.GetMineAsync(default, default).ReturnsForAnyArgs([
            Membership(plan: "Місячний"), Membership(remaining: 0), Membership(current: false), Membership(paused: true), Membership(unlimited: true)]);

        var cut = RenderProgress();

        Assert.Empty(cut.FindAll("[data-testid=learning-reward]"));
        Assert.Empty(cut.FindAll(".lp-label"));
    }

    [Fact]
    public void AFailedRead_OfTheMemberships_LeavesTheRewardsOutAndTheRestStands()
    {
        VisitedWeeksAgo(0);
        _memberships.GetMineAsync(default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("boom"));

        var cut = RenderProgress();

        Assert.Empty(cut.FindAll("[data-testid=learning-reward]"));
        Assert.Single(cut.FindAll(".lp-streak"));
    }

    [Fact]
    public void APersonWithNoVisitsAndNoBadges_SeesNeitherTheStreakNorTheRow()
    {
        var cut = RenderProgress();

        Assert.Empty(cut.FindAll(".lp-label"));
        Assert.Empty(cut.FindAll(".lp-row"));
    }

    [Fact]
    public void TheStreak_IsTheNumber_ItsWords_AndTwelveBars_WithTheStreakWeeksAtFullStrength()
    {
        VisitedWeeksAgo(0, 1, 1, 2, 5);

        var cut = RenderProgress();

        Assert.Equal("Streak", cut.Find(".lp-label").TextContent.Trim());
        Assert.Equal("3", cut.Find(".lp-streak-number").TextContent.Trim());
        Assert.Equal("weeks in a row", cut.Find(".lp-streak-words").TextContent.Trim());
        var bars = cut.FindAll(".lp-bar");
        Assert.Equal(12, bars.Count);
        Assert.Equal(["lp-bar--h1", "lp-bar--h2", "lp-bar--h1"], bars.TakeLast(3).Select(b => b.ClassList.Single(c => c.StartsWith("lp-bar--h", StringComparison.Ordinal))));
        Assert.All(bars.TakeLast(3), b => Assert.DoesNotContain("lp-bar--before", b.ClassList));
        Assert.Contains("lp-bar--before", bars[6].ClassList);
        Assert.Contains("lp-bar--empty", bars[7].ClassList);
    }

    [Fact]
    public void TheRunningWeekWithNoVisitYet_LeavesTheStreakEndingLastWeek()
    {
        VisitedWeeksAgo(1, 2);

        var cut = RenderProgress();
        var bars = cut.FindAll(".lp-bar");

        Assert.Equal("2", cut.Find(".lp-streak-number").TextContent.Trim());
        Assert.DoesNotContain("lp-bar--before", bars[10].ClassList);
        Assert.DoesNotContain("lp-bar--before", bars[9].ClassList);
        Assert.Contains("lp-bar--empty", bars[11].ClassList);
    }

    [Fact]
    public async Task TheBadgesRow_CountsEarnedOfAll_AndOpensTheSheetWithTheRead()
    {
        VisitedWeeksAgo(0);
        var earned = BadgeRule("Перше заняття", "attendance");
        var ahead = BadgeRule("Десять занять", "crown");
        _rules.GetByOwnerAsync(Teacher, false, Arg.Any<CancellationToken>()).Returns([earned, ahead]);
        _grants.GetRuleBadgesAsync(GamificationSubject.OfActor(Me), Arg.Any<CancellationToken>())
            .Returns([RewardGrant.GrantBadgeFromRule(null, GamificationSubject.OfActor(Me), earned.Id, earned.Badge!.Value, "s", Now)]);
        AchievementsOverviewDto? opened = null;

        var cut = RenderProgress(o => opened = o);
        Assert.Equal("1 of 2", cut.Find(".lp-row-count").TextContent.Trim());
        await cut.Find(".lp-row").ClickAsync(new());

        Assert.NotNull(opened);
        Assert.Equal(2, opened.Badges.Count);
    }

    [Fact]
    public void AFailedRead_LeavesTheSectionOut_AndDoesNotBreakTheCell()
    {
        _visits.GetLiveBySubjectAsync(default, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("boom"));

        var cut = RenderProgress();

        Assert.Empty(cut.FindAll(".lp-label"));
        Assert.Empty(cut.FindAll(".lp-row"));
    }

    [Fact]
    public void TheSheet_ShowsEarnedFirst_AsTintedCircles_AndTheRestDashed_EachWithItsRulesGlyphAndName()
    {
        var overview = new AchievementsOverviewDto(true, 2, [.. Enumerable.Repeat(1, 12)],
        [
            new BadgeOverviewDto(Guid.NewGuid(), "Перше заняття", "attendance", null, Earned: true, Now),
            new BadgeOverviewDto(Guid.NewGuid(), "Десять занять", "crown", null, Earned: false, null),
        ]);

        var cut = Render<LearningBadgesSheet>(p => p.Add(c => c.Overview, overview));

        Assert.Equal("Badges", cut.Find(".lbs-title").TextContent.Trim());
        Assert.Equal("1 of 2 earned", cut.Find(".lbs-sub").TextContent.Trim());
        var badges = cut.FindAll(".lbs-badge");
        Assert.Contains("lbs-badge--earned", badges[0].ClassList);
        Assert.Contains("lbs-badge--ahead", badges[1].ClassList);
        Assert.Equal("Перше заняття — earned", badges[0].GetAttribute("aria-label"));
        Assert.Equal("Десять занять — not earned yet", badges[1].GetAttribute("aria-label"));
        Assert.Equal(["Перше заняття", "Десять занять"], cut.FindAll(".lbs-name").Select(n => n.TextContent.Trim()));
        Assert.Equal(2, cut.FindAll(".lbs-circle svg").Count);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
