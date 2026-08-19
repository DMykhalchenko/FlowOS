// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #2818 — a null year clears the practice-start declaration, mirroring SetPractitionerBioCommand: the edit
// form's «Практикую з» field saves the same way whether the practitioner is setting the year or clearing
// it (there is no separate clear path in the UI).
public sealed record SetPractitionerPracticeSinceCommand(PlatformActorId ActorId, int? Year);

public sealed class SetPractitionerPracticeSinceHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetPractitionerPracticeSinceHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SetPractitionerPracticeSinceCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        if (command.Year is { } year)
            profile.SetPracticeSince(year, DateTimeOffset.UtcNow);
        else
            profile.ClearPracticeSince();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
