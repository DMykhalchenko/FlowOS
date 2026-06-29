using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #1782 — the assist barrel (component-canon §6a). The focused (front) card is lowest in the thumb
// zone; the rest recede upward. Empty cards navigate directly; the end-of-feed card reveals a detail.
public sealed class FlowFeedAssistTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<FeedAssistCardView> ThreeCards =
    [
        new("room", "Нова роль", "…або як Хост", "Простір для занять.", "/activate"),
        new("teacher-profile", "Нова роль", "Спробувати як Учитель", "Ділитися практикою.", "/activate"),
        new("search", "Почати", "Знайти практиків і студії", "Хто веде поруч.", "/discover"),
    ];

    [Fact]
    public void Empty_RendersAllCards_FocusOnLast()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "Тихо у ваших дисциплінах")
            .Add(p => p.Cards, ThreeCards));

        Assert.Contains("Знайти практиків і студії", cut.Markup);
        Assert.Contains("…або як Хост", cut.Markup);

        // The focused card is the LAST one — the front/lowest plane.
        var cards = cut.FindAll(".fa-card");
        Assert.Equal(3, cards.Count);
        Assert.DoesNotContain("fa-card--focus", cards[0].ClassList);
        Assert.Contains("fa-card--focus", cards[^1].ClassList);
    }

    [Fact]
    public void Empty_CardsAreAnchors_WithCorrectHref()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "h")
            .Add(p => p.Cards, ThreeCards));

        var anchors = cut.FindAll("a.fa-card");
        Assert.Equal(3, anchors.Count);
        Assert.Equal("/activate", anchors[0].GetAttribute("href"));
        Assert.Equal("/discover", anchors[^1].GetAttribute("href"));
    }

    [Fact]
    public void Sub_InterpolatesDisciplineNames()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "h")
            .Add(p => p.SubHeadline, "На «{disciplines}» немає подій.")
            .Add(p => p.Disciplines, "Хатха · Yin")
            .Add(p => p.Cards, ThreeCards));

        Assert.Contains("Хатха · Yin", cut.Markup);
        Assert.DoesNotContain("{disciplines}", cut.Markup);
    }

    [Fact]
    public void InlineLink_RendersWhenProvided()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "h")
            .Add(p => p.SubHeadline, "s")
            .Add(p => p.InlineLinkText, "Змінити дисципліни →")
            .Add(p => p.InlineLinkHref, "/me/settings/disciplines")
            .Add(p => p.Cards, ThreeCards));

        var link = cut.Find("a.fa-flink");
        Assert.Equal("/me/settings/disciplines", link.GetAttribute("href"));
        Assert.Contains("Змінити дисципліни", link.TextContent);
    }

    [Fact]
    public void EndOfFeed_RendersSingleFocusedButton_NotAnchor()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "Це поки все")
            .Add(p => p.IsEndOfFeed, true)
            .Add(p => p.Cards, new[] { ThreeCards[^1] }));

        Assert.Empty(cut.FindAll("a.fa-card"));          // end-of-feed card is a button → opens detail
        var card = cut.Find("button.fa-card");
        Assert.Contains("fa-card--focus", card.ClassList);
        Assert.Empty(cut.FindAll(".fa-sheet"));          // detail closed until tapped
    }

    [Fact]
    public void EndOfFeed_Tap_RevealsDetailSheet_WithCtaHref()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "Це поки все")
            .Add(p => p.IsEndOfFeed, true)
            .Add(p => p.Cards, new[] { ThreeCards[^1] }));

        cut.Find("button.fa-card").Click();

        var cta = cut.Find("a.fa-sheet-cta");
        Assert.Equal("/discover", cta.GetAttribute("href"));
        Assert.Contains("Знайти практиків і студії", cut.Find(".fa-sheet-title").TextContent);
    }

    [Fact]
    public void EndOfFeed_TapThenScrim_ClosesDetail()
    {
        var cut = Render<FlowFeedAssist>(ps => ps
            .Add(p => p.Headline, "h")
            .Add(p => p.IsEndOfFeed, true)
            .Add(p => p.Cards, new[] { ThreeCards[^1] }));

        cut.Find("button.fa-card").Click();
        Assert.NotEmpty(cut.FindAll(".fa-sheet"));

        cut.Find(".fa-scrim").Click();
        Assert.Empty(cut.FindAll(".fa-sheet"));
    }
}
