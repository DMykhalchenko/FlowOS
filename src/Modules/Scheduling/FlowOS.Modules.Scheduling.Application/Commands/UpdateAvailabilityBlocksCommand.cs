// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// TRC-TBD-SCHEDULING-AVAILABILITY (#4479) — named per google-calendar-blueprint.md Pattern B's
// UpdateAvailabilityBlocks(practitionerId, blocks) sequence, made real for the first time. This command
// exists and is fully tested in isolation; it is deliberately NOT wired to a caller yet — that is the
// cross-epic follow-up task named in epic #4431 ("wire #4401's sync job to call the new command"), not
// this Feature's scope. See OrphanedHandlerGuardTests.KnownOrphans for the tracking entry.
public sealed record AvailabilityBlockInput(DateTimeOffset StartUtc, DateTimeOffset EndUtc);

public sealed record UpdateAvailabilityBlocksCommand(
    PlatformActorId PractitionerId,
    DateTimeOffset WindowStartUtc,
    DateTimeOffset WindowEndUtc,
    IReadOnlyList<AvailabilityBlockInput> Blocks);

public sealed class UpdateAvailabilityBlocksHandler
{
    private readonly IPractitionerAvailabilityRepository _repository;

    public UpdateAvailabilityBlocksHandler(IPractitionerAvailabilityRepository repository) => _repository = repository;

    public async Task HandleAsync(UpdateAvailabilityBlocksCommand command, CancellationToken cancellationToken)
    {
        var availability = await _repository.GetByActorAsync(command.PractitionerId, cancellationToken).ConfigureAwait(false);

        if (availability is null)
        {
            availability = PractitionerAvailability.Create(command.PractitionerId);
            _repository.Add(availability);
        }

        var freshRanges = command.Blocks
            .Select(b => new TimeRange(b.StartUtc, b.EndUtc))
            .ToList();

        availability.ReplaceRangesInWindow(command.WindowStartUtc, command.WindowEndUtc, freshRanges, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
