// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #9276 — the slug is derived from the name and the index on it is platform-wide, so two people sharing
// a name (or two studios inviting the same one) would hit 23505 on the second insert. A taken slug falls
// back to the opaque one; the person picks a readable one later through ActivateTeacher.
internal static class FreeSlugProfileFactory
{
    public static async Task<PractitionerProfile> CreateAsync(
        IPractitionerProfileRepository profiles,
        PlatformActorId actorId,
        string displayName,
        CancellationToken cancellationToken)
    {
        var profile = PractitionerProfile.Create(actorId, displayName);
        if (await profiles.FindBySlugAsync(profile.Slug, cancellationToken).ConfigureAwait(false) is not null)
            profile.SetSlug(PractitionerSlug.Opaque(profile.Id));

        return profile;
    }
}
