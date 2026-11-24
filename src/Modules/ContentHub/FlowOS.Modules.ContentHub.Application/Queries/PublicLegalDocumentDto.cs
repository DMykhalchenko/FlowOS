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
    DateTimeOffset? PublishedAt,
    string? ChangeSummary = null,
    IReadOnlyList<PublicLegalVersionDto>? PreviousVersions = null)
{
    public static PublicLegalDocumentDto From(
        LegalDocument document, LegalDocumentTranslation translation, IReadOnlyList<PublicLegalVersionDto>? previousVersions = null) => new(
        document.Kind,
        translation.Locale.Value,
        translation.Title,
        translation.Body.Markdown,
        document.Version.Value,
        // Non-null by the aggregate's own guarantee: EffectiveFrom is set at Publish and this DTO is
        // only ever built from a published document.
        document.EffectiveFrom!.Value,
        document.PublishedAt,
        translation.ChangeSummary,
        previousVersions ?? []);
}

/// <summary>One earlier version in the public «Попередні» list (D32-K-L2): its number and the day it took effect. Never a draft, never a body.</summary>
public sealed record PublicLegalVersionDto(int Version, DateTimeOffset EffectiveFrom);
