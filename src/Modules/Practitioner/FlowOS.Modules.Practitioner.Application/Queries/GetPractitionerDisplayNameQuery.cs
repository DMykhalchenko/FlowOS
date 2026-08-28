// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #4642 — a cross-module caller (a landlord resolving who a rent charge's payer is) needs only the
// name, never the rest of the profile (bio, gallery, disciplines, location). GetOwnPractitionerProfileQuery
// is named and shaped for the practitioner reading THEIR OWN full profile; reusing it here for a THIRD
// PARTY's identity would both over-fetch and read past a caller who has no business seeing those fields.
public sealed record GetPractitionerDisplayNameQuery(PlatformActorId ActorId);

public sealed class GetPractitionerDisplayNameHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public GetPractitionerDisplayNameHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<string?> HandleAsync(
        GetPractitionerDisplayNameQuery query, CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        return profile?.DisplayName;
    }
}
