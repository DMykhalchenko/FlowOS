// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace FlowOS.Tests.Component;

// #7373 / D17-Q2…Q4 — the indicator (the test context renders the default, English resources; the Ukrainian ones are the same keys in SharedResource.uk.resx) «Ліміт» draws the answer of the week read: a dot, a panel, and nothing at all for a Pro owner.
public sealed class EventWizardQuotaIndicatorTests : FlowOSTestContext
{
    // Wednesday 14 Oct 2026 is in the week 12–18 Oct; the checked week is the one after it.
    private static readonly DateOnly Today = new(2026, 10, 14);

    private IRenderedComponent<EventWizardQuotaIndicator> RenderIndicator(OnlineWeekQuota? quota) =>
        Render<EventWizardQuotaIndicator>(p => p.Add(x => x.Quota, quota).Add(x => x.Today, Today));

    [Fact]
    public void AProOwner_HasNoIndicator()
    {
        Assert.Empty(RenderIndicator(new OnlineWeekQuota(null, true, default)).FindAll(".wzq"));
        Assert.Empty(RenderIndicator(null).FindAll(".wzq"));
    }

    [Fact]
    public void AFreeWeek_ShowsTheLabelAndAGreenDot_AndDoesNotBlockNext()
    {
        var quota = new OnlineWeekQuota(1, true, new DateOnly(2026, 10, 19));
        var cut = RenderIndicator(quota);

        Assert.DoesNotContain("wzq--taken", cut.Find(".wzq").ClassList);
        Assert.Equal("Limit", cut.Find(".wzq-btn span").TextContent);
        Assert.False(quota.BlocksNext);
    }

    [Fact]
    public void ATakenWeek_SaysSoInTextAndNotOnlyInColour_AndBlocksNext()
    {
        var quota = new OnlineWeekQuota(1, false, new DateOnly(2026, 10, 19));
        var cut = RenderIndicator(quota);

        Assert.Contains("wzq--taken", cut.Find(".wzq").ClassList);
        Assert.Equal("Limit · taken", cut.Find(".wzq-btn span").TextContent);
        Assert.Equal("Limit: taken", cut.Find(".wzq-btn").GetAttribute("aria-label"));
        Assert.True(quota.BlocksNext);
    }

    [Fact]
    public void ATap_OpensThePanel_WithTheLimit_TheStatusAndTheProRow_AndASecondTapClosesIt()
    {
        var cut = RenderIndicator(new OnlineWeekQuota(1, true, new DateOnly(2026, 10, 19)));
        Assert.Empty(cut.FindAll(".wzq-panel"));
        Assert.Equal("false", cut.Find(".wzq-btn").GetAttribute("aria-expanded"));

        cut.Find(".wzq-btn").Click();

        Assert.Equal("true", cut.Find(".wzq-btn").GetAttribute("aria-expanded"));
        Assert.Equal("Without Pro · 1 online per week", cut.Find(".wzq-title").TextContent);
        Assert.Equal("free", cut.Find(".wzq-status").TextContent);
        Assert.Equal("Pro — no limit. Offline — always no limit.", cut.Find(".wzq-note").TextContent);
        Assert.Empty(cut.FindAll(".wzq-panel button"));

        cut.Find(".wzq-btn").Click();
        Assert.Empty(cut.FindAll(".wzq-panel"));
    }

    [Fact]
    public void ATakenWeeksPanel_SaysTaken()
    {
        var cut = RenderIndicator(new OnlineWeekQuota(1, false, new DateOnly(2026, 10, 19)));

        cut.Find(".wzq-btn").Click();

        Assert.Equal("taken", cut.Find(".wzq-status").TextContent);
    }

    [Fact]
    public void TheStrip_IsTheWeeksOfTheMonth_PastGrey_CurrentHighlighted_FutureOutline()
    {
        var cut = RenderIndicator(new OnlineWeekQuota(1, true, new DateOnly(2026, 10, 19)));
        cut.Find(".wzq-btn").Click();

        var weeks = cut.FindAll(".wzq-week");

        Assert.Equal(["28–4", "5–11", "12–18", "19–25", "26–1"], weeks.Select(w => w.TextContent).ToArray());
        Assert.Equal(
            ["wzq-week--past", "wzq-week--past", "wzq-week--cur", "wzq-week--future", "wzq-week--future"],
            weeks.Select(w => w.ClassList.Last(c => c.StartsWith("wzq-week--"))).ToArray());
        Assert.Equal("date", weeks[2].GetAttribute("aria-current"));
        Assert.Null(weeks[3].GetAttribute("aria-current"));
    }

    [Fact]
    public void Escape_ClosesThePanel()
    {
        var cut = RenderIndicator(new OnlineWeekQuota(1, true, new DateOnly(2026, 10, 19)));
        cut.Find(".wzq-btn").Click();

        cut.Find(".wzq").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(".wzq-panel"));
    }

    [Fact]
    public void ATapOutsideThePanel_ClosesIt()
    {
        var cut = RenderIndicator(new OnlineWeekQuota(1, true, new DateOnly(2026, 10, 19)));
        cut.Find(".wzq-btn").Click();

        cut.Find(".wzq-scrim").Click();

        Assert.Empty(cut.FindAll(".wzq-panel"));
    }
}
