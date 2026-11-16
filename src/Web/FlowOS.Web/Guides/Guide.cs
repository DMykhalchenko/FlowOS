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
    DateOnly? FirstPublished = null);
