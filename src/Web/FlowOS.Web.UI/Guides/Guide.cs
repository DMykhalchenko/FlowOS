// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Guides;

/// <summary>One run of text in a paragraph: plain, bold, or a link. A link points inside FlowOS (<c>/…</c>) or at <c>https://</c>, nowhere else.</summary>
public sealed record GuideInline(string Text, bool Bold = false, string? Href = null);

/// <summary>A block of a guide's body — the small markdown subset <see cref="GuideParser"/> reads, so a guide cannot carry raw HTML.</summary>
public abstract record GuideBlock;

public sealed record GuideHeading(int Level, string Text, bool IsFaq = false) : GuideBlock;

public sealed record GuideParagraph(IReadOnlyList<GuideInline> Inlines) : GuideBlock;

public sealed record GuideList(IReadOnlyList<IReadOnlyList<GuideInline>> Items) : GuideBlock;

public sealed record GuideTable(IReadOnlyList<string> Header, IReadOnlyList<IReadOnlyList<IReadOnlyList<GuideInline>>> Rows) : GuideBlock;

/// <summary>
/// The embedded block of the nearest classes (#10319, boards Guide / DeskGuide): the next <see cref="Limit"/> classes of a catalogue page — a city, a group, optionally a district and a space — read from the database when the
/// page is drawn. It draws nothing when there are none.
/// </summary>
public sealed record GuideClassesBlock(string City, string Group, string? District, string? Space, int Limit) : GuideBlock;

/// <summary>
/// A how-to clip of one function (#12020, boards Guide / DeskGuide / GuideVideoStates): a muted looping video that loads only when it comes on screen, with its caption under it — the same text is
/// its accessible name. <see cref="Clip"/> is one of <see cref="GuideClips.Known"/>, the files shipped in <c>wwwroot/media/guides</c>.
/// </summary>
public sealed record GuideVideoBlock(string Clip, string Caption) : GuideBlock;

/// <summary>Who a guide speaks to at its end (board GuideVideoStates): a learners' guide asks teachers and spaces to add their space, a guide for teachers and spaces offers to start free.
/// <see cref="Spaces"/> is a guide for space owners (#12023): the same «Почати безкоштовно» card, leading to the space sign-up instead of the teacher's.</summary>
public enum GuideAudience
{
    Learners,
    Teachers,
    Spaces,
}

/// <summary>The role card at the end of a guide (board GuideVideoStates): a kicker, the guide's own heading and sentence, and one key whose words and address follow <see cref="Audience"/>. One per guide.</summary>
public sealed record GuideCallBlock(GuideAudience Audience, string Heading, string Text) : GuideBlock;

/// <summary>A question of a guide's FAQ and its answer as plain text — what <c>FAQPage</c> markup says, only ever a real question with its real answer (visibility baseline §5).</summary>
public sealed record GuideFaqItem(string Question, string Answer);

public sealed record Guide(
    string Slug,
    string Title,
    string Description,
    string Kicker,
    DateOnly Updated,
    bool Published,
    IReadOnlyList<GuideBlock> Blocks,
    IReadOnlyList<GuideFaqItem> Faq,
    // DEC-413 item 3 — the day of the first publication, for Article.datePublished; null when the file does not say (nothing is invented).
    DateOnly? FirstPublished = null,
    // #12036: the city a guide is about, as the slug of the city table (`city: kyiv`); null for a guide of no one city. CityName is filled by the catalogue from that table.
    string? CitySlug = null,
    string? CityName = null)
{
    /// <summary>Who the guide speaks to, by its role card; a guide with no card is the learners' (#12036, the shelves of <c>/guides</c>).</summary>
    public GuideAudience Audience => Blocks.OfType<GuideCallBlock>().FirstOrDefault()?.Audience ?? GuideAudience.Learners;
}
