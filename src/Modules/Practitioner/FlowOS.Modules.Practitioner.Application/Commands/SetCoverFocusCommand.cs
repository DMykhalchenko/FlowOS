// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// D52-G1, DEC-424 — where the cover photo (the first of the gallery) is cropped around, for both its shapes. Resolved BY ACTOR like every gallery command.
public sealed record SetCoverFocusCommand(PlatformActorId ActorId, double X, double Y);

public sealed class SetCoverFocusHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetCoverFocusHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SetCoverFocusCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.SetCoverFocus(CoverFocus.From(command.X, command.Y));

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
