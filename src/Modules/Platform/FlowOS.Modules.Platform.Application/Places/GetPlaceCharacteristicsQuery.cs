// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record GetPlaceCharacteristicsQuery(TenantId TenantId);

public sealed class GetPlaceCharacteristicsHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;

    public GetPlaceCharacteristicsHandler(IPlaceCharacteristicsRepository repository)
        => _repository = repository;

    public async Task<PlaceCharacteristicsDto?> HandleAsync(
        GetPlaceCharacteristicsQuery query,
        CancellationToken cancellationToken)
    {
        var characteristics = await _repository
            .FindAsync(query.TenantId, cancellationToken)
            .ConfigureAwait(false);

        return characteristics is null ? null : PlaceCharacteristicsDto.From(characteristics);
    }
}
