// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetOwnPractitionerProfileQuery(PlatformActorId ActorId);

public sealed class GetOwnPractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public GetOwnPractitionerProfileHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto?> HandleAsync(
        GetOwnPractitionerProfileQuery query,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(query.ActorId, cancellationToken)
            .ConfigureAwait(false);

        return profile is null ? null : PractitionerProfileDto.From(profile);
    }
}
