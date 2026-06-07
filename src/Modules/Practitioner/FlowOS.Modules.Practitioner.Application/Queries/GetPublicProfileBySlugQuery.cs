using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetPublicProfileBySlugQuery(string Slug);

public sealed class GetPublicProfileBySlugHandler
{
    private readonly IPractitionerProfileRepository _profiles;
    private readonly ITrustLedgerRepository _ledgers;

    public GetPublicProfileBySlugHandler(
        IPractitionerProfileRepository profiles,
        ITrustLedgerRepository ledgers)
    {
        _profiles = profiles;
        _ledgers = ledgers;
    }

    public async Task<PublicPractitionerProfileDto?> HandleAsync(
        GetPublicProfileBySlugQuery query,
        CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindBySlugAsync(query.Slug, cancellationToken).ConfigureAwait(false);

        if (profile is null || profile.Status != PractitionerStatus.Active)
            return null;

        var actorId = profile.ActorId;
        var ledger = await _ledgers.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);

        var trust = ledger is not null
            ? TrustLedgerSummaryDto.From(ledger, ledger.EntryCount)
            : null;

        return PublicPractitionerProfileDto.From(profile, trust);
    }
}
