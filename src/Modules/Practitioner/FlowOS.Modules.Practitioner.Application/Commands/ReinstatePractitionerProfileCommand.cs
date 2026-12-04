// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record ReinstatePractitionerProfileCommand(PractitionerProfileId ProfileId, OperatorContext Operator);

public sealed class ReinstatePractitionerProfileHandler
{
    private readonly IPractitionerProfileRepository _repository;
    private readonly TimeProvider _clock;

    public ReinstatePractitionerProfileHandler(IPractitionerProfileRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<PractitionerProfileDto> HandleAsync(
        ReinstatePractitionerProfileCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindAsync(command.ProfileId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.Reinstate(_clock.GetUtcNow(), command.Operator.Actor);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
