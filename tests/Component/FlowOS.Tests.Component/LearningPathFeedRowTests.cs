// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.LearningPaths;
using Xunit;

namespace FlowOS.Tests.Component;

// #6848 — a learning-plan row carries its status as the coloured mark above the time (StatusSuffix), the
// eyebrow tier is empty, and the title letter still names the plan.
public sealed class LearningPathFeedRowTests : FlowOSTestContext
{
    private static LearningPathFeedItem Row(string status, string label) => new(
        new LearningPathListItemDto(Guid.NewGuid(), "master-jedi", "Мастер Джедай", status, 3, null, DateTimeOffset.UtcNow.AddDays(-5)),
        label, "3 кроки");

    [Fact]
    public void TheStatus_IsTheRightColumnMark_AboveTheTime_NotTheEyebrow()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row("Published", "Опубліковано")));

        var right = cut.Find(".fc-right");
        var status = right.QuerySelector(".fc-status-label")!;
        var time = right.QuerySelector(".fc-rtime")!;

        Assert.Equal("Опубліковано", status.TextContent.Trim());
        Assert.True(status.CompareDocumentPosition(time).HasFlag(AngleSharp.Dom.DocumentPositions.Following));
        Assert.Equal(string.Empty, cut.Find(".fc-studio").TextContent.Trim());
        Assert.Equal("Мастер Джедай", cut.Find(".fc-title").TextContent.Trim());
    }

    [Theory]
    [InlineData("Published", "fc-status-label--positive")]
    [InlineData("Draft", "fc-status-label--warning")]
    public void TheStatusInk_FollowsTheState(string status, string expectedClass)
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row(status, "x")));

        Assert.Contains(expectedClass, cut.Find(".fc-status-label").ClassList);
    }

    [Fact]
    public void AnArchivedPlan_KeepsTheNeutralInk()
    {
        var cut = Render<FlowCard>(p => p.Add(c => c.Item, Row("Archived", "В архіві")));

        var classes = cut.Find(".fc-status-label").ClassList;
        Assert.DoesNotContain("fc-status-label--positive", classes);
        Assert.DoesNotContain("fc-status-label--warning", classes);
    }
}
