// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record GetPlaceNearbyQuery(TenantId TenantId);

public sealed class GetPlaceNearbyHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;

    public GetPlaceNearbyHandler(IPlaceCharacteristicsRepository repository) => _repository = repository;

    // A tenant that never declared anything reads as empty, the same as the amenities: no opinion.
    public async Task<PlaceNearbyDto> HandleAsync(GetPlaceNearbyQuery query, CancellationToken cancellationToken)
    {
        var characteristics = await _repository.FindAsync(query.TenantId, cancellationToken).ConfigureAwait(false);

        return characteristics is null ? new PlaceNearbyDto(query.TenantId, []) : PlaceNearbyDto.From(characteristics);
    }
}
