// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record GetPlacePowerOutageQuery(TenantId TenantId);

/// <param name="Queue">The queue the host declared, or null.</param>
/// <param name="HasGenerator">The premises declared an emergency power source (<c>power.generator</c>): the outage line then says so.</param>
public sealed record PlacePowerOutageDto(string? Queue, bool HasGenerator);

public sealed class GetPlacePowerOutageHandler
{
    public const string GeneratorAmenityKey = "power.generator";

    private readonly IPlaceCharacteristicsRepository _repository;

    public GetPlacePowerOutageHandler(IPlaceCharacteristicsRepository repository) => _repository = repository;

    public async Task<PlacePowerOutageDto> HandleAsync(GetPlacePowerOutageQuery query, CancellationToken cancellationToken)
    {
        var characteristics = await _repository.FindAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return characteristics is null
            ? new PlacePowerOutageDto(null, false)
            : new PlacePowerOutageDto(
                characteristics.PowerOutageQueue,
                characteristics.Amenities.Any(a => string.Equals(a.Key, GeneratorAmenityKey, StringComparison.OrdinalIgnoreCase)));
    }
}
