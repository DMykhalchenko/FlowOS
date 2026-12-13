// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record SetDisciplinesWelcomedCommand(
    TenantId TenantId,
    IReadOnlyList<string> DisciplineNames,
    string Actor);

public sealed class SetDisciplinesWelcomedHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;
    private readonly IDisciplineTaxonomyReader _taxonomy;

    public SetDisciplinesWelcomedHandler(
        IPlaceCharacteristicsRepository repository,
        IDisciplineTaxonomyReader taxonomy)
    {
        _repository = repository;
        _taxonomy = taxonomy;
    }

    public async Task<PlaceCharacteristicsDto> HandleAsync(
        SetDisciplinesWelcomedCommand command,
        CancellationToken cancellationToken)
    {
        var characteristics = await _repository
            .GetOrCreateAsync(command.TenantId, cancellationToken)
            .ConfigureAwait(false);

        // #7670: nothing new outside the system list. A name the space already holds (one the list has since dropped) stays until someone decides about it —
        // refusing it would block every later choice of the space.
        var validated = new List<string>(command.DisciplineNames.Count);
        foreach (var name in command.DisciplineNames)
        {
            if (!_taxonomy.TryGetElement(name, out _) && !characteristics.DisciplinesWelcomed.Contains(name, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("place.discipline_unknown");
            validated.Add(name);
        }

        characteristics.SetDisciplinesWelcomed(validated, command.Actor, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PlaceCharacteristicsDto.From(characteristics);
    }
}
