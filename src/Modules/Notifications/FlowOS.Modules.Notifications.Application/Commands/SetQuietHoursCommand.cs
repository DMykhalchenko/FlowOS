// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record SetQuietHoursCommand(
    PlatformActorId ActorId, bool IsEnabled, TimeOnly Start, TimeOnly End, string TimeZoneId);

// Upserts a person's quiet-hours window (#2861). Validation (timezone, non-empty window) lives in the
// aggregate/value object and surfaces as a dot-namespaced InvalidOperationException the Web client localizes.
public sealed class SetQuietHoursHandler
{
    private readonly IQuietHoursRepository _repository;

    public SetQuietHoursHandler(IQuietHoursRepository repository) => _repository = repository;

    public async Task<QuietHoursDto> HandleAsync(SetQuietHoursCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            existing.Set(command.IsEnabled, command.Start, command.End, command.TimeZoneId);
        }
        else
        {
            existing = PlatformQuietHours.Create(
                command.ActorId, command.IsEnabled, command.Start, command.End, command.TimeZoneId);
            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return QuietHoursDto.From(existing);
    }
}
