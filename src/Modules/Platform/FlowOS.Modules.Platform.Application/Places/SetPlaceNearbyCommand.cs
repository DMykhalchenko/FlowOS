// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record SetPlaceNearbyCommand(TenantId TenantId, IReadOnlyList<PlaceNearbyItemDto> Nearby, string Actor);

// The whole set is replaced, like SetPlaceAmenities. The aggregate enforces the shape of each row; this handler turns the names a client
// sends into the domain's own values, and a name it does not know is a typed refusal, never an exception from Enum.Parse.
public sealed class SetPlaceNearbyHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;

    public SetPlaceNearbyHandler(IPlaceCharacteristicsRepository repository) => _repository = repository;

    public async Task<PlaceNearbyDto> HandleAsync(SetPlaceNearbyCommand command, CancellationToken cancellationToken)
    {
        var nearby = command.Nearby.Select(Build).ToList();

        var characteristics = await _repository.GetOrCreateAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        characteristics.SetNearby(nearby, command.Actor, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PlaceNearbyDto.From(characteristics);
    }

    // A null element of the list is as unreadable as an unknown kind, and answers the same.
    private static PlaceNearby Build(PlaceNearbyItemDto? dto)
    {
        if (dto is null || !Enum.TryParse<PlaceNearbyKind>(dto.Kind, ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
            throw new InvalidOperationException(DomainErrorCodes.Place.NearbyKindInvalid);

        PlaceNearbyPlace? place = null;
        if (dto.Place is not null)
        {
            if (!Enum.TryParse<PlaceNearbyPlace>(dto.Place, ignoreCase: false, out var parsed) || !Enum.IsDefined(parsed))
                throw new InvalidOperationException(DomainErrorCodes.Place.NearbyPlaceInvalid);
            place = parsed;
        }

        return PlaceNearby.Build(kind, dto.Metres, place);
    }
}
