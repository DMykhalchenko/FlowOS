// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #3966 — the by-WHO twin of GetPractitionersByDisciplineQuery, for a caller that already has a roster of
// actor ids from elsewhere (a class list) rather than a discipline to search by.
// PublicOnly (#9975, #9974): the answer feeds a PUBLIC surface (Discover's undeclared-teacher fallback), so it also leaves out whoever the operator hid from the catalogue, a profile whose slug is shaped like a phone
// number, and everyone while the hiding projection is not seeded. The default is the plain lookup of people the caller already knows (a leader invitation), which none of those rules concern.
public sealed record GetPractitionersByActorIdsQuery(IReadOnlyList<PlatformActorId> ActorIds, bool PublicOnly = false);

public sealed class GetPractitionersByActorIdsHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly IPractitionerHiddenActors _hiddenActors;

    public GetPractitionersByActorIdsHandler(IPractitionerProfileRepository repository, IPractitionerHiddenActors hiddenActors)
    {
        _repository = repository;
        _hiddenActors = hiddenActors;
    }

    public async Task<IReadOnlyList<PractitionerProfileDto>> HandleAsync(
        GetPractitionersByActorIdsQuery query,
        CancellationToken cancellationToken)
    {
        var profiles = await _repository
            .GetByActorIdsAsync(query.ActorIds, cancellationToken)
            .ConfigureAwait(false);

        if (query.PublicOnly)
        {
            var hidden = await _hiddenActors.GetAsync(HidingLevels.Catalogue, cancellationToken).ConfigureAwait(false);
            profiles = [.. profiles.Where(p => p.IsLinkable && !hidden.Hides(p.ActorId))];
        }

        return profiles.Select(PractitionerProfileDto.From).ToList();
    }
}
