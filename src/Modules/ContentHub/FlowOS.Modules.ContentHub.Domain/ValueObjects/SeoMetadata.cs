// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Modules.ContentHub.Domain.ValueObjects;

/// <summary>Optional search-engine and social-share metadata for a content page.</summary>
public readonly record struct SeoMetadata(
    string? MetaTitle,
    string? MetaDescription,
    string? OgImageUrl)
{
    public static readonly SeoMetadata Empty = new(null, null, null);

    public const int DescriptionExcerptMaxLength = 155;

    /// <summary>Practical title length before a search-engine snippet truncates it — not the persisted column width (#4847).</summary>
    public const int TitleExcerptMaxLength = 60;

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

    /// <summary>Normalises a host-typed field: blank/whitespace-only becomes null rather than "".</summary>
    public static SeoMetadata Create(string? metaTitle, string? metaDescription, string? ogImageUrl) =>
        new(Normalize(metaTitle), Normalize(metaDescription), Normalize(ogImageUrl));

    /// <summary>
    /// A filled field always wins over anything derived (invariant). A blank <see cref="MetaTitle"/>
    /// falls back to the page title; a blank <see cref="MetaDescription"/> falls back to an excerpt of
    /// the page's first rich-text block, and to the title only when the page has no text at all; a
    /// blank <see cref="OgImageUrl"/> falls back to the page's first image block. The fields then read
    /// as override, not as invent.
    /// </summary>
    public EffectiveSeo Effective(string title, string? firstRichTextMarkdown, string? firstImageMediaRef)
    {
        var effectiveTitle = string.IsNullOrWhiteSpace(MetaTitle) ? title : MetaTitle;

        var effectiveDescription = string.IsNullOrWhiteSpace(MetaDescription)
            ? ExcerptOf(firstRichTextMarkdown) ?? title
            : MetaDescription;

        var explicitOgImageUrl = string.IsNullOrWhiteSpace(OgImageUrl) ? null : OgImageUrl;
        var effectiveOgImageMediaRef = explicitOgImageUrl is null && !string.IsNullOrWhiteSpace(firstImageMediaRef)
            ? firstImageMediaRef
            : null;

        return new EffectiveSeo(effectiveTitle, effectiveDescription, explicitOgImageUrl, effectiveOgImageMediaRef);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? ExcerptOf(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return null;

        var text = MarkdownImagePattern.Replace(markdown, string.Empty);
        text = MarkdownLinkPattern.Replace(text, "$1");
        text = MarkdownLineMarkerPattern.Replace(text, string.Empty);
        text = MarkdownEmphasisPairPattern.Replace(text, "$1");
        text = MarkdownCodeOrStrikePattern.Replace(text, string.Empty);
        text = WhitespacePattern.Replace(text, " ").Trim();

        if (text.Length == 0) return null;
        if (text.Length <= DescriptionExcerptMaxLength) return text;

        // Never cut inside a surrogate pair (e.g. an emoji spanning two UTF-16 units) — back up one
        // unit first so the excerpt never ends on a lone high surrogate.
        var cutLength = char.IsHighSurrogate(text[DescriptionExcerptMaxLength - 1])
            ? DescriptionExcerptMaxLength - 1
            : DescriptionExcerptMaxLength;

        var cut = text[..cutLength];
        var lastSpace = cut.LastIndexOf(' ');
        if (lastSpace > 0) cut = cut[..lastSpace];
        return cut.TrimEnd() + "…";
    }
}
