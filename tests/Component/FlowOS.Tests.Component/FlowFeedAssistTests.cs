using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// Assist actions render inline on the feed row-law as AssistRows (Smith 2026-07-07: the perspective
// barrel + card/detail-sheet are retired; «Змінити дисципліни» is just a trailing AssistRow).
public sealed class FlowFeedAssistTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FeedAssistCardView> ThreeCards =
    [
        new("room", "Нова роль", "…або як Хост", "Простір для занять.", "/activate"),
        new("teacher-profile", "Нова роль", "Спробувати як Учитель", "Ділитися практикою.", "/activate"),
        new("search", "Почати", "Знайти практиків і студії", "Хто веде поруч.", "/discover"),
    ];

    [Fact]
    public void Cards_RenderAsAssistRows_WithHrefs()
    {
        var cut = Render<FlowFeedAssist>(ps => ps.Add(p => p.Cards, ThreeCards));

        var rows = cut.FindAll("a.asr");
        Assert.Equal(3, rows.Count);
        Assert.Equal("/activate", rows[0].GetAttribute("href"));
        Assert.Equal("/discover", rows[^1].GetAttribute("href"));
        Assert.Contains("Знайти практиків і студії", cut.Markup);
        Assert.Contains("…або як Хост", cut.Markup);
    }

    [Fact]
    public void RendersNoBarrelOrHeadlineBlock()
    {
        var cut = Render<FlowFeedAssist>(ps => ps.Add(p => p.Cards, ThreeCards));

        Assert.Empty(cut.FindAll(".fa-card"));   // barrel retired
        Assert.Empty(cut.FindAll(".fa-ft"));     // no separate headline block (§6a)
        Assert.Empty(cut.FindAll(".fa-sheet"));  // no detail sheet variant
    }

    [Fact]
    public void RefineLink_RendersAsTrailingAssistRow()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.InlineLinkText, "Змінити дисципліни")
            .Add(p => p.InlineLinkHref, "/me/settings/disciplines")
            .Add(p => p.Cards, ThreeCards));

        var rows = cut.FindAll("a.asr");
        Assert.Equal(4, rows.Count);   // 3 cards + the refine row
        var refine = rows[^1];
        Assert.Equal("/me/settings/disciplines", refine.GetAttribute("href"));
        Assert.Contains("Змінити дисципліни", refine.TextContent);
    }
}
