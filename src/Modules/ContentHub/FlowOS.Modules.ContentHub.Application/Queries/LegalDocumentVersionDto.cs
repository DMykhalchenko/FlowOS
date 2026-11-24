// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>
/// One version of a legal document as an AUTHOR sees it — every locale it carries, not a single
/// resolved one, and whatever its status.
/// </summary>
/// <remarks>
/// The authoring counterpart to <see cref="PublicLegalDocumentDto"/>, and deliberately a different
/// shape: a reader gets one language and only ever sees the published version, while an author needs
/// to see which translations exist (Publish refuses a version with none) and which versions have been
/// superseded. Collapsing the two would force the public read to carry an author's view of the world.
/// </remarks>
public sealed record LegalDocumentVersionDto(
    Guid Id,
    LegalDocumentKind Kind,
    int Version,
    LegalDocumentStatus Status,
    DateTimeOffset? EffectiveFrom,
    DateTimeOffset? PublishedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<LegalDocumentTranslationDto> Translations)
{
    public static LegalDocumentVersionDto From(LegalDocument document) => new(
        document.Id.Value,
        document.Kind,
        document.Version.Value,
        document.Status,
        document.EffectiveFrom,
        document.PublishedAt,
        document.UpdatedAt,
        [.. document.Translations.Select(LegalDocumentTranslationDto.From)]);
}

public sealed record LegalDocumentTranslationDto(string Locale, string Title, string BodyMarkdown, string? ChangeSummary = null)
{
    public static LegalDocumentTranslationDto From(LegalDocumentTranslation translation) =>
        new(translation.Locale.Value, translation.Title, translation.Body.Markdown, translation.ChangeSummary);
}
