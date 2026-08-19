// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Aggregates;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetPublicProfileBySlugQuery(string Slug);

public sealed class GetPublicProfileBySlugHandler
{
    private readonly IPractitionerProfileRepository _profiles;

    public GetPublicProfileBySlugHandler(IPractitionerProfileRepository profiles)
        => _profiles = profiles;

    public async Task<PublicPractitionerProfileDto?> HandleAsync(
        GetPublicProfileBySlugQuery query,
        CancellationToken cancellationToken)
    {
        var profile = await _profiles.FindBySlugAsync(query.Slug, cancellationToken).ConfigureAwait(false);

        if (profile is null || profile.Status != PractitionerStatus.Active)
            return null;

        return PublicPractitionerProfileDto.From(profile);
    }
}
