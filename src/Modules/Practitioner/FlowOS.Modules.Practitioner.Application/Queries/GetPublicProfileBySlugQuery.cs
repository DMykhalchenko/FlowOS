// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetPublicProfileBySlugQuery(string Slug);

public sealed class GetPublicProfileBySlugHandler
{
    private readonly IPractitionerProfileRepository _profiles;
    private readonly IPractitionerHiddenActors _hiddenActors;

    public GetPublicProfileBySlugHandler(IPractitionerProfileRepository profiles, IPractitionerHiddenActors hiddenActors)
    {
        _profiles = profiles;
        _hiddenActors = hiddenActors;
    }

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

        // #10012, DEC-139 item 4 — a person hidden EVERYWHERE (a locked account) has no direct link either; at Catalogue the link still answers. Not seeded fails closed (item 8).
        var hiddenEverywhere = await _hiddenActors.GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        if (hiddenEverywhere.Hides(profile.ActorId))
            return null;

        return PublicPractitionerProfileDto.From(profile);
    }
}
