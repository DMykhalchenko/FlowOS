// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record SetDigestCadenceCommand(PlatformActorId ActorId, DigestCadence Cadence);

// Upserts a person's digest cadence (#2862).
public sealed class SetDigestCadenceHandler
{
    private readonly IDigestPreferenceRepository _repository;

    public SetDigestCadenceHandler(IDigestPreferenceRepository repository) => _repository = repository;

    public async Task<DigestPreferenceDto> HandleAsync(SetDigestCadenceCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
        {
            existing.Set(command.Cadence);
        }
        else
        {
            existing = PlatformDigestPreference.Create(command.ActorId, command.Cadence);
            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return DigestPreferenceDto.From(existing);
    }
}
