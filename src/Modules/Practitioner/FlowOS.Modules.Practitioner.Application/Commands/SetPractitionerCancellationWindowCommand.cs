// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #6311 — the teacher's own booking-cancellation window, applied to bookings on the venue-less classes
// they own. The practitioner-side counterpart of SetTenantCancellationWindowCommand (#5621).
public sealed record SetPractitionerCancellationWindowCommand(PlatformActorId ActorId, int Hours);

public sealed class SetPractitionerCancellationWindowHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public SetPractitionerCancellationWindowHandler(IPractitionerProfileRepository repository)
        => _repository = repository;

    public async Task<PractitionerProfileDto> HandleAsync(
        SetPractitionerCancellationWindowCommand command,
        CancellationToken cancellationToken)
    {
        var profile = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("practitioner.profile_not_found");

        profile.SetCancellationWindowHours(command.Hours);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PractitionerProfileDto.From(profile);
    }
}
