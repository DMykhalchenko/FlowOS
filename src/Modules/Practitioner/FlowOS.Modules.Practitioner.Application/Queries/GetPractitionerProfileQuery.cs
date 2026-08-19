// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetPractitionerProfileQuery(PractitionerProfileId Id);

public sealed class GetPractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public GetPractitionerProfileHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto?> HandleAsync(
        GetPractitionerProfileQuery query,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(query.Id, cancellationToken).ConfigureAwait(false);
        return profile is null ? null : PractitionerProfileDto.From(profile);
    }
}
