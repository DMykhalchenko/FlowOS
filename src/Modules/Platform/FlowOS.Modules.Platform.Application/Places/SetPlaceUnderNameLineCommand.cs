// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

/// <summary>Sets the line under the name of a space (D19-S3): up to two keys of the space's own amenities / nearby rows, in order; empty clears it.</summary>
public sealed record SetPlaceUnderNameLineCommand(TenantId TenantId, IReadOnlyList<string> Keys, string Actor);

public sealed class SetPlaceUnderNameLineHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;
    private readonly TimeProvider _clock;

    public SetPlaceUnderNameLineHandler(IPlaceCharacteristicsRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(SetPlaceUnderNameLineCommand command, CancellationToken cancellationToken)
    {
        var characteristics = await _repository.GetOrCreateAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        characteristics.SetUnderNameKeys(command.Keys, command.Actor, _clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
