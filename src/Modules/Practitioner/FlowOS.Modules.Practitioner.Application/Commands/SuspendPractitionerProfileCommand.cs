// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record SuspendPractitionerProfileCommand(
    PractitionerProfileId ProfileId, string ReasonCode, OperatorContext Operator);

public sealed class SuspendPractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SuspendPractitionerProfileHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SuspendPractitionerProfileCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.Suspend(command.ReasonCode, command.Operator.Actor);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
