// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #3966 — the by-WHO twin of GetPractitionersByDisciplineQuery, for a caller that already has a roster of
// actor ids from elsewhere (a class list) rather than a discipline to search by.
public sealed record GetPractitionersByActorIdsQuery(IReadOnlyList<PlatformActorId> ActorIds);

public sealed class GetPractitionersByActorIdsHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public GetPractitionersByActorIdsHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<IReadOnlyList<PractitionerProfileDto>> HandleAsync(
        GetPractitionersByActorIdsQuery query,
        CancellationToken cancellationToken)
    {
        var profiles = await _repository
            .GetByActorIdsAsync(query.ActorIds, cancellationToken)
            .ConfigureAwait(false);

        return profiles.Select(PractitionerProfileDto.From).ToList();
    }
}
