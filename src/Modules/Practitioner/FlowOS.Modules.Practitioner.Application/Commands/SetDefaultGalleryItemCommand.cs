// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #3310 — designate (or, with a null ItemRef, un-designate) the gallery photo the practitioner's profile
// drum opens on. The profile is resolved BY ACTOR, so a practitioner can only ever act on their own
// gallery: there is no id on the wire for another profile to be named by.
public sealed record SetDefaultGalleryItemCommand(PlatformActorId ActorId, string? ItemRef);

public sealed class SetDefaultGalleryItemHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetDefaultGalleryItemHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SetDefaultGalleryItemCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        if (string.IsNullOrWhiteSpace(command.ItemRef))
            profile.ClearDefaultGalleryItem();
        else
            profile.SetDefaultGalleryItem(MediaRef.From(command.ItemRef));

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
