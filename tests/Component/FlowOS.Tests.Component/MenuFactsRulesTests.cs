// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.LearningPaths;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class MenuFactsRulesTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 2, 12, 30, 0, TimeSpan.Zero);

    private static MenuClassFact Class(string title, int fromHour, int toHour) =>
        new(title, new DateTimeOffset(2026, 11, 2, fromHour, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 2, toHour, 0, 0, TimeSpan.Zero));

    [Fact]
    public void SpaceToday_TheClassOnRightNowLeads_AndTheNextOneFollows()
    {
        var today = MenuFactsRules.SpaceToday([Class("Вечірня віньяса", 19, 20), Class("Мобільність", 12, 13), Class("Ранкова хатха", 8, 9)], Noon);

        Assert.Equal("Мобільність", today.Now!.Title);
        Assert.Equal("Вечірня віньяса", today.Then!.Title);
        Assert.True(MenuFactsRules.IsLive(today.Now, Noon));
    }

    [Fact]
    public void SpaceToday_WithNothingOnYet_LeadsWithTheNextClass_AndIsNotLive()
    {
        var today = MenuFactsRules.SpaceToday([Class("Вечірня віньяса", 19, 20), Class("Йога-нідра", 21, 22)], Noon);

        Assert.Equal("Вечірня віньяса", today.Now!.Title);
        Assert.Equal("Йога-нідра", today.Then!.Title);
        Assert.False(MenuFactsRules.IsLive(today.Now, Noon));
    }

    [Fact]
    public void SpaceToday_AfterTheLastClass_HasNothing()
    {
        var today = MenuFactsRules.SpaceToday([Class("Ранкова хатха", 8, 9)], Noon);

        Assert.Null(today.Now);
        Assert.Null(today.Then);
    }

    [Fact]
    public void ActivePlans_DropsFinishedOnes_AndLeadsWithTheNearestToTheEnd()
    {
        var plans = MenuFactsRules.ActivePlans([new("Основи віньяси", "Марія Б.", 3, 8), new("Пілатес для спини", "Простір Дихання", 5, 6), new("Готовий", null, 4, 4), new("Порожній", null, 0, 0)]);

        Assert.Equal(["Пілатес для спини", "Основи віньяси"], plans.Select(p => p.Title).ToArray());
    }

    // #13924 — a plan by levels or by hours counts by its own measure; a plan that was left is no longer the person's.
    [Fact]
    public void PlansOf_CountLevelsAndHours_AndDropTheOnesNoLongerActive()
    {
        var steps = new StudentEnrollmentSummary(null, null, PlanOwner.Practitioner(PlatformActorId.New()), Guid.NewGuid(), Guid.NewGuid(), "Steps", "Active", default, null, 8, 3);
        var levels = steps with { LearningPathTitle = "Levels", Form = "Levels", LevelName = "Basic", LevelIndex = 1, LevelCount = 3, RequiredTotal = 0, RequiredComplete = 0 };
        var hours = steps with { LearningPathTitle = "Hours", Form = "Hours", HoursMinutes = 750, HoursGoalMinutes = 2400, RequiredTotal = 0, RequiredComplete = 0 };

        var plans = MenuFactsRules.PlansOf([steps, levels, hours, steps with { LearningPathTitle = "Left", Status = "Withdrawn" }]);

        Assert.Equal(
            [("Steps", 3, 8, "Steps"), ("Levels", 1, 3, "Levels"), ("Hours", 750, 2400, "Hours")],
            plans.Select(p => (p.Title, p.Done, p.Total, p.Form)));
    }
}
