using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.ContentHub;

namespace FlowOS.Tests.Component;

public sealed class ContentReadingTimeTests
{
    [Fact]
    public void Minutes_IsAtLeastOne_ForAShortPage()
    {
        Assert.Equal(1, ContentReadingTime.Minutes([Text("two words")]));
        Assert.Equal(1, ContentReadingTime.Minutes([]));
    }

    [Fact]
    public void Minutes_RoundsUp_AtTwoHundredWordsAMinute()
    {
        var words = string.Join(' ', Enumerable.Repeat("word", 201));

        Assert.Equal(2, ContentReadingTime.Minutes([Text(words)]));
    }

    [Fact]
    public void Minutes_CountsHeadingsAndText_NotCtaOrEmbed()
    {
        var words = string.Join(' ', Enumerable.Repeat("word", 150));
        var heading = Block("Heading") with { HeadingText = words };
        var cta = Block("Cta") with { CtaLabel = words, CtaUrl = "/x" };

        Assert.Equal(1, ContentReadingTime.Minutes([heading, cta]));
        Assert.Equal(2, ContentReadingTime.Minutes([heading, Text(words)]));
    }

    private static ContentBlockDto Text(string markdown) => Block("RichText") with { Markdown = markdown };

    private static ContentBlockDto Block(string type) =>
        new(Guid.NewGuid(), 0, type, null, null, null, null, null, null, null, null, null, null, null, null);
}
