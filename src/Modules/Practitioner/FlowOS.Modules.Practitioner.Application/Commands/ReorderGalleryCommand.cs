// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #9377, DEC-177 — set the order of the practitioner's own gallery; the first photo is the cover. The profile is resolved BY ACTOR, like every
// gallery command, so there is no id on the wire for another profile to be named by.
public sealed record ReorderGalleryCommand(PlatformActorId ActorId, IReadOnlyList<string> ItemRefs);

public sealed class ReorderGalleryHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public ReorderGalleryHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        ReorderGalleryCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.ReorderGallery([.. command.ItemRefs.Select(MediaRef.From)]);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
