// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record ActivatePractitionerProfileCommand(PractitionerProfileId ProfileId);

public sealed class ActivatePractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public ActivatePractitionerProfileHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        ActivatePractitionerProfileCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.Activate();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
