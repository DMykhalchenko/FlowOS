// SPDX-License-Identifier: Apache-2.0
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

    /// <summary>Normalises a host-typed field: blank/whitespace-only becomes null rather than "".</summary>
    public static SeoMetadata Create(string? metaTitle, string? metaDescription, string? ogImageUrl) =>
        new(Normalize(metaTitle), Normalize(metaDescription), Normalize(ogImageUrl));

    /// <summary>
    /// A filled field always wins over anything derived (invariant). A blank <see cref="MetaTitle"/>
    /// falls back to the page title; a blank <see cref="MetaDescription"/> falls back to an excerpt of
    /// the page's first rich-text block that has text, and to the title only when the page has no text at all; a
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

    private static string? ExcerptOf(string? markdown) => MarkdownExcerpt.Of(markdown, DescriptionExcerptMaxLength);
}
