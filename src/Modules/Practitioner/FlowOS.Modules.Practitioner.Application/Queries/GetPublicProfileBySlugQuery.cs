// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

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
        // #5229 — a malformed handle answers exactly as an unowned one does. This route is anonymous
        // and takes anything without a slash, so "not a slug" is not a mistake to report back; telling
        // the two apart would also make the door an oracle for which handles are well-formed.
        if (!PractitionerSlug.TryFrom(query.Slug, out var slug))
            return null;

        var profile = await _profiles.FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);

        if (profile is null || profile.Status != PractitionerStatus.Active)
            return null;

        return PublicPractitionerProfileDto.From(profile);
    }
}
