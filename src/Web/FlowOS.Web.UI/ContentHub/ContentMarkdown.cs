// SPDX-License-Identifier: Apache-2.0
using Ganss.Xss;
using Markdig;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace FlowOS.Web.ContentHub;

// Renders tenant-authored RichText Markdown to sanitized HTML for public pages. Markdig produces the
// HTML from Markdown syntax only (raw HTML in the source is disabled); HtmlSanitizer then strips any
// scripts, event handlers, and javascript:/data: URIs so authored content can never inject active
// markup into a visitor's page (#1866 — previously the raw Markdown source was shown verbatim).
public static class ContentMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UseAutoLinks()
        .Build();

    private static readonly MarkdownPipeline OutlinePipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UseAutoLinks()
        .UseAutoIdentifiers()
        .Build();

    private static readonly HtmlSanitizer Sanitizer = new();

    // The default sanitizer drops `id`, and tenant-authored text must keep dropping it (an authored id
    // could shadow a page element). Only the outline path — platform-owned legal documents — keeps it.
    private static readonly HtmlSanitizer OutlineSanitizer = CreateOutlineSanitizer();

    public static string ToSafeHtml(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        var html = Markdown.ToHtml(markdown, Pipeline);
        return Sanitizer.Sanitize(html);
    }

    // Same sanitising path as ToSafeHtml, plus an id on every heading and the level-2 outline a
    // table of contents links to. Kept apart from ToSafeHtml so the other public pages keep their
    // heading markup unchanged.
    public static (string Html, IReadOnlyList<OutlineEntry> Outline) ToSafeHtmlWithOutline(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return (string.Empty, []);

        var document = Markdown.Parse(markdown, OutlinePipeline);
        var outline = document
            .Descendants<HeadingBlock>()
            .Where(heading => heading.Level == 2 && heading.GetAttributes().Id is not null)
            .Select(heading => new OutlineEntry(heading.GetAttributes().Id!, HeadingText(heading)))
            .ToArray();

        return (OutlineSanitizer.Sanitize(Markdown.ToHtml(document, OutlinePipeline)), outline);
    }

    private static HtmlSanitizer CreateOutlineSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedAttributes.Add("id");
        return sanitizer;
    }

    private static string HeadingText(HeadingBlock heading) =>
        string.Concat(
            heading.Inline?.Descendants().Select(inline => inline switch
            {
                LiteralInline literal => literal.Content.ToString(),
                CodeInline code => code.Content,
                _ => string.Empty,
            }) ?? []);

    public sealed record OutlineEntry(string Id, string Text);
}
