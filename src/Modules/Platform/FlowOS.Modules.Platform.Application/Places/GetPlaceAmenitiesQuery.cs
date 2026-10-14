// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record GetPlaceAmenitiesQuery(TenantId TenantId);

public sealed class GetPlaceAmenitiesHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;

    public GetPlaceAmenitiesHandler(IPlaceCharacteristicsRepository repository) => _repository = repository;

    // A tenant that never declared anything reads as empty, the same as DisciplinesWelcomed: no opinion.
    public async Task<PlaceAmenitiesDto> HandleAsync(GetPlaceAmenitiesQuery query, CancellationToken cancellationToken)
    {
        var characteristics = await _repository.FindAsync(query.TenantId, cancellationToken).ConfigureAwait(false);

        return characteristics is null
            ? new PlaceAmenitiesDto(query.TenantId, [], [])
            : PlaceAmenitiesDto.From(characteristics);
    }
}
