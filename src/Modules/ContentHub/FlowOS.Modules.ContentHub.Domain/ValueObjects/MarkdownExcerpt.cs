// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>
/// A short plain-text line cut from a page's markdown: the search-engine description of <see cref="SeoMetadata"/> and the
/// one-line excerpt under a page's title in a space's «Сторінки» list (D52-X36). The author writes nothing for either —
/// the server cuts it from the text the page already has.
/// </summary>
public static class MarkdownExcerpt
{
    private static readonly Regex MarkdownImagePattern = new(@"!\[[^\]]*\]\([^)]*\)", RegexOptions.Compiled);
    private static readonly Regex MarkdownLinkPattern = new(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.Compiled);
    private static readonly Regex MarkdownLineMarkerPattern =
        new(@"^\s{0,3}(?:(?:#{1,6}|>|[-*+]|\d+\.)\s+)+", RegexOptions.Compiled | RegexOptions.Multiline);

    // Only a marker PAIR not touching a word character is emphasis — `studio_yoga_odesa` and
    // `info_contact@example.com` have no such pair, so their underscores survive untouched.
    private static readonly Regex MarkdownEmphasisPairPattern =
        new(@"(?<![\w\\])[*_]{1,3}(?!\s)(.+?)(?<!\s)[*_]{1,3}(?!\w)", RegexOptions.Compiled);
    private static readonly Regex MarkdownCodeOrStrikePattern = new(@"[`~]+", RegexOptions.Compiled);
    private static readonly Regex WhitespacePattern = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex BlankLinePattern = new(@"\r?\n[ \t]*\r?\n", RegexOptions.Compiled);
    private static readonly Regex HeadingLinePattern = new(@"^\s{0,3}#{1,6}\s.*$", RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>Whether any text is left once the markup is taken away: an empty block, or one with only an image, has nothing to cut a line from.</summary>
    public static bool HasText(string? markdown) => Of(markdown, int.MaxValue) is not null;

    /// <summary>The start of the text without markup, cut at a word to at most <paramref name="maxLength"/> characters and closed with «…» when it was cut; null when there is no text.</summary>
    public static string? Of(string? markdown, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;

        var text = MarkdownImagePattern.Replace(markdown, string.Empty);
        text = MarkdownLinkPattern.Replace(text, "$1");
        text = MarkdownLineMarkerPattern.Replace(text, string.Empty);
        text = MarkdownEmphasisPairPattern.Replace(text, "$1");
        text = MarkdownCodeOrStrikePattern.Replace(text, string.Empty);
        text = WhitespacePattern.Replace(text, " ").Trim();

        if (text.Length == 0) return null;
        if (text.Length <= maxLength) return text;

        // Never cut inside a surrogate pair (e.g. an emoji spanning two UTF-16 units) — back up one
        // unit first so the excerpt never ends on a lone high surrogate.
        var cutLength = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;

        var cut = text[..cutLength];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace > 0) cut = cut[..lastSpace];
        return cut.TrimEnd() + "…";
    }

    /// <summary>The same, from the FIRST PARAGRAPH that has text (a paragraph ends at the first blank line): the line never runs into the next paragraph, and a paragraph that is only an image is passed over.</summary>
    public static string? FirstParagraphOf(string? markdown, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;

        foreach (var paragraph in BlankLinePattern.Split(markdown.Trim()))
        {
            // A heading line is a title, not a paragraph of text: it is passed over, and the text under it (if the heading and the text are not
            // separated by a blank line) is what the line is cut from.
            var text = Of(HeadingLinePattern.Replace(paragraph, string.Empty), maxLength);
            if (text is not null) return text;
        }

        return null;
    }
}
