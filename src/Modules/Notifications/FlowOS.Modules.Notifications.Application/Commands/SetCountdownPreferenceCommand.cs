// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record SetCountdownPreferenceCommand(PlatformActorId ActorId, CountdownThreshold Threshold);

// Upserts a person's countdown threshold (#7371); writing the value already held changes nothing.
public sealed class SetCountdownPreferenceHandler
{
    private readonly ICountdownPreferenceRepository _repository;

    public SetCountdownPreferenceHandler(ICountdownPreferenceRepository repository) => _repository = repository;

    public async Task HandleAsync(SetCountdownPreferenceCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            existing.Set(command.Threshold);
        else
            await _repository.AddAsync(PlatformCountdownPreference.Create(command.ActorId, command.Threshold), cancellationToken).ConfigureAwait(false);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
