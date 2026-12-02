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
    IReadOnlyList<PublicLegalVersionDto>? PreviousVersions = null,
    // #7558 (DEC-324) — the next version, published and not yet in force; null when none waits.
    PublicLegalUpcomingDto? Upcoming = null,
    // #7558 — set when THIS is that next version, opened by its number before its date: the version still in force.
    int? InForceVersion = null)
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

public sealed record PublicLegalUpcomingDto(int Version, DateTimeOffset EffectiveFrom, string? ChangeSummary);
