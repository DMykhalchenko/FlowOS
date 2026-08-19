// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// A blank Bio clears it — the edit form's «Про себе» textarea saves the same way whether the practitioner
// is writing a bio or wiping it, so one command covers both (there is no separate ClearBio path in the UI).
public sealed record SetPractitionerBioCommand(PlatformActorId ActorId, string? Bio);

public sealed class SetPractitionerBioHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetPractitionerBioHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SetPractitionerBioCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        if (string.IsNullOrWhiteSpace(command.Bio))
            profile.ClearBio();
        else
            profile.SetBio(new PractitionerBio(command.Bio));

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
