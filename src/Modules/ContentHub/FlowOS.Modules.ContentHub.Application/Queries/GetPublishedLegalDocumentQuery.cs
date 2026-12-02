// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;

namespace FlowOS.Modules.ContentHub.Application.Queries;

/// <param name="RequestedLocale">The reader's culture.</param>
/// <param name="DefaultLocale">
/// The product default to fall back to. Passed in rather than read from a constant here because the
/// supported-culture set is owned by the Web layer (<c>SupportedCultures</c>), and duplicating it in
/// the Application layer is exactly how the two drift apart.
/// </param>
public sealed record GetPublishedLegalDocumentQuery(
    LegalDocumentKind Kind,
    string RequestedLocale,
    string DefaultLocale,
    // #7558 — the number of the announced version to open before its date (`?version=N`); any other number serves the version in force.
    int? Version = null);

public sealed class GetPublishedLegalDocumentQueryHandler
{
    private readonly ILegalDocumentRepository _repository;

    public GetPublishedLegalDocumentQueryHandler(ILegalDocumentRepository repository) => _repository = repository;

    /// <summary>
    /// Returns null when no version of this kind is published — an ordinary state on an anonymous
    /// route, rendered as a "not available yet" surface. Deliberately not an exception, mirroring
    /// <see cref="GetPublishedPlatformPageBySlugQueryHandler"/>.
    /// </summary>
    public async Task<PublicLegalDocumentDto?> HandleAsync(GetPublishedLegalDocumentQuery query, CancellationToken ct)
    {
        var published = await _repository.FindPublishedAsync(query.Kind, ct).ConfigureAwait(false);
        if (published is null)
            return null;

        var announced = await _repository.FindAnnouncedAsync(query.Kind, ct).ConfigureAwait(false);
        var opensAnnounced = announced is not null && query.Version == announced.Version.Value;
        var document = opensAnnounced ? announced! : published;

        var translation = Resolve(document, query.RequestedLocale, query.DefaultLocale);

        // A published document with no translation at all cannot happen — Publish refuses it — but a
        // caller asking for a locale nobody has written is ordinary, and is served the fallback.
        if (translation is null)
            return null;

        // «Попередні» (D32-K-L2): the versions of this kind that were in force before this one, newest first. A draft was never in force, and this one is not its own predecessor.
        var previous = (await _repository.ListAsync(query.Kind, ct).ConfigureAwait(false))
            .Where(d => d.Id != document.Id
                        && d.Status is LegalDocumentStatus.Published or LegalDocumentStatus.Superseded
                        && d.Version.Value < document.Version.Value
                        && d.EffectiveFrom is not null)
            .OrderByDescending(d => d.Version.Value)
            .Select(d => new PublicLegalVersionDto(d.Version.Value, d.EffectiveFrom!.Value))
            .ToList();

        var dto = PublicLegalDocumentDto.From(document, translation, previous);
        if (opensAnnounced)
            return dto with { InForceVersion = published.Version.Value };

        // DEC-324 — the banner of the next version: its number, its date and its own «що зміниться», in the reader's language where written.
        return announced is { EffectiveFrom: { } from }
            ? dto with { Upcoming = new PublicLegalUpcomingDto(announced.Version.Value, from, Resolve(announced, query.RequestedLocale, query.DefaultLocale)?.ChangeSummary) }
            : dto;
    }

    // Requested → product default → any available. A legal document must never render blank because
    // one translation is late; serving the wrong language is recoverable, serving nothing is not.
    private static LegalDocumentTranslation? Resolve(LegalDocument document, string requested, string fallback)
    {
        if (TryParse(requested, out var requestedLocale))
        {
            var match = document.FindTranslation(requestedLocale);
            if (match is not null)
                return match;
        }

        if (TryParse(fallback, out var fallbackLocale))
        {
            var match = document.FindTranslation(fallbackLocale);
            if (match is not null)
                return match;
        }

        return document.Translations.FirstOrDefault();
    }

    // A malformed culture string arriving from a request header is a bad input, not a fault — it
    // simply fails to match and the chain moves on.
    private static bool TryParse(string value, out LocaleCode locale)
    {
        try
        {
            locale = LocaleCode.Create(value);
            return true;
        }
        catch (InvalidOperationException)
        {
            locale = default;
            return false;
        }
    }
}
