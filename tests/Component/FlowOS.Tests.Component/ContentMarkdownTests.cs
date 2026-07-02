using FlowOS.Web.ContentHub;

namespace FlowOS.Tests.Component;

public sealed class ContentMarkdownTests
{
    [Fact]
    public void ToSafeHtml_RendersMarkdownSyntaxToHtml()
    {
        var html = ContentMarkdown.ToSafeHtml("# Title\n\nsome **bold** and _italic_ text");

        Assert.Contains("<h1", html);
        Assert.Contains("<strong>bold</strong>", html);
        Assert.Contains("<em>italic</em>", html);
        Assert.DoesNotContain("**bold**", html);
        Assert.DoesNotContain("# Title", html);
    }

    [Fact]
    public void ToSafeHtml_RendersList()
    {
        var html = ContentMarkdown.ToSafeHtml("- one\n- two");

        Assert.Contains("<ul>", html);
        Assert.Contains("<li>one</li>", html);
    }

    [Fact]
    public void ToSafeHtml_NeverEmitsALiveScriptTag()
    {
        var html = ContentMarkdown.ToSafeHtml("hello <script>alert('xss')</script> world");

        // Raw HTML is disabled, so the tag is escaped to inert text — never a live <script> element.
        Assert.DoesNotContain("<script", html);
    }

    [Fact]
    public void ToSafeHtml_StripsJavascriptUriLinks()
    {
        var html = ContentMarkdown.ToSafeHtml("[click](javascript:alert(1))");

        Assert.DoesNotContain("javascript:", html);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ToSafeHtml_BlankInput_ReturnsEmpty(string? input)
    {
        Assert.Equal(string.Empty, ContentMarkdown.ToSafeHtml(input));
    }
}
