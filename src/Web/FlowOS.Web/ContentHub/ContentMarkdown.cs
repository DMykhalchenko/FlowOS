// SPDX-License-Identifier: Apache-2.0
using Ganss.Xss;
using Markdig;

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

    private static readonly HtmlSanitizer Sanitizer = new();

    public static string ToSafeHtml(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
            return string.Empty;

        var html = Markdown.ToHtml(markdown, Pipeline);
        return Sanitizer.Sanitize(html);
    }
}
