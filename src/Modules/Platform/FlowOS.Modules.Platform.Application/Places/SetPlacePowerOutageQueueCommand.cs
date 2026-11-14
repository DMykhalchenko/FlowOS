// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

/// <summary>Sets (or, with null / blank, clears) the grid operator's outage queue of a studio's premises (#10379, DEC-409).</summary>
public sealed record SetPlacePowerOutageQueueCommand(TenantId TenantId, string? Queue, string Actor);

public sealed class SetPlacePowerOutageQueueHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;
    private readonly TimeProvider _clock;

    public SetPlacePowerOutageQueueHandler(IPlaceCharacteristicsRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(SetPlacePowerOutageQueueCommand command, CancellationToken cancellationToken)
    {
        var characteristics = await _repository.GetOrCreateAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        characteristics.SetPowerOutageQueue(command.Queue, command.Actor, _clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
