// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <summary>One published legal document, already resolved to a single locale for rendering.</summary>
public sealed record PublicLegalDocumentDto(
    LegalDocumentKind Kind,
    string Locale,
    string Title,
    string BodyMarkdown,
    int Version,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? PublishedAt)
{
    public static PublicLegalDocumentDto From(LegalDocument document, LegalDocumentTranslation translation) => new(
        document.Kind,
        translation.Locale.Value,
        translation.Title,
        translation.Body.Markdown,
        document.Version.Value,
        // Non-null by the aggregate's own guarantee: EffectiveFrom is set at Publish and this DTO is
        // only ever built from a published document.
        document.EffectiveFrom!.Value,
        document.PublishedAt);
}
