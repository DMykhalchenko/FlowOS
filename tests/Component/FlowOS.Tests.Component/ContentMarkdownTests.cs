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
    public void ToSafeHtmlWithOutline_GivesHeadingsAnIdAndListsOnlyLevelTwo()
    {
        var (html, outline) = ContentMarkdown.ToSafeHtmlWithOutline("# Top\n\n## Who we are\n\n### Detail\n\n## Your data");

        Assert.Equal(["Who we are", "Your data"], outline.Select(entry => entry.Text));
        Assert.Equal(["who-we-are", "your-data"], outline.Select(entry => entry.Id));
        Assert.Contains("id=\"who-we-are\"", html);
    }

    [Fact]
    public void ToSafeHtmlWithOutline_KeepsInlineCodeAndEmphasisInTheEntryText()
    {
        var (_, outline) = ContentMarkdown.ToSafeHtmlWithOutline("## The `data-cc-open` **button**");

        Assert.Equal("The data-cc-open button", Assert.Single(outline).Text);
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

    // #3057 — AngleSharp CVE-2026-54570 (mXSS). HtmlSanitizer parses with AngleSharp, and versions before
    // 1.5.0 mishandle MathML `annotation-xml`: HTML inside it is treated as MathML, and
    // HtmlMarkupFormatter leaves `<` and `>` unescaped in attribute values — so sanitized output can
    // re-parse in the browser as live markup. HtmlSanitizer 9.0.892 (latest) pins AngleSharp 0.17.1
    // exactly, so we cannot upgrade away from it.
    //
    // The reason that is survivable here is upstream of the sanitizer, and this test exists so it is a
    // CHECKED fact rather than my reading of the pipeline: Markdig runs with `.DisableHtml()`, so
    // author-supplied raw HTML is escaped to text and the payload never reaches AngleSharp's parser as
    // markup. If anyone ever enables raw HTML in that pipeline, these fail — which is exactly the moment
    // the AngleSharp version stops being a papercut and becomes an XSS.
    [Theory]
    [InlineData("<math><annotation-xml encoding=\"text/html\"><img src=x onerror=alert(1)></annotation-xml></math>")]
    [InlineData("<math><annotation-xml encoding=\"application/xhtml+xml\"><script>alert(1)</script></annotation-xml></math>")]
    [InlineData("<a title=\"&quot;&gt;&lt;img src=x onerror=alert(1)&gt;\">x</a>")]
    public void ToSafeHtml_TheMxssShapeFromCve202654570_NeverSurvivesAsLiveMarkup(string payload)
    {
        var html = ContentMarkdown.ToSafeHtml(payload);

        // The assertion is about LIVE MARKUP, not about the strings. A first draft of this test also
        // forbade the substring "onerror" and failed — on output that is completely safe:
        // `&lt;img src=x onerror=alert(1)&gt;` is text a browser renders as characters, never an element.
        // Forbidding the word would have been a test asserting the wrong property, and "fixing" the code
        // to satisfy it would have been worse than leaving it alone.
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<annotation-xml", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);

        // And it was NEUTRALISED, not silently dropped — the difference matters, because a sanitizer that
        // deletes the payload and one that escapes it fail differently when the next version changes.
        Assert.Contains("&lt;", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// The property the one above depends on, asserted directly: raw HTML in the Markdown source is inert
    /// text by the time anything parses it. This is the single load-bearing fact of #3057's exposure
    /// assessment, so it gets its own name rather than living implicitly inside a payload test.
    /// </summary>
    [Fact]
    public void ToSafeHtml_RawHtmlInTheSource_IsEscapedToText_SoNoAttackerMarkupReachesTheParser()
    {
        var html = ContentMarkdown.ToSafeHtml("<div id=\"mine\">text</div>");

        Assert.DoesNotContain("<div", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;div", html, StringComparison.OrdinalIgnoreCase);
    }
}
