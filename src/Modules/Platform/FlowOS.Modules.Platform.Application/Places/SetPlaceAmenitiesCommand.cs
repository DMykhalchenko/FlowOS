// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record SetPlaceAmenitiesCommand(
    TenantId TenantId,
    IReadOnlyList<PlaceAmenityDto> Amenities,
    IReadOnlyList<OwnAmenityDto> OwnAmenities,
    string Actor);

// The catalogue says which amenity exists and which detail it takes; the aggregate enforces the shape of
// the values. This handler is where the two meet, because the aggregate does not know the catalogue.
public sealed class SetPlaceAmenitiesHandler
{
    private readonly IPlaceCharacteristicsRepository _repository;
    private readonly ICatalogueReader _catalogue;

    public SetPlaceAmenitiesHandler(IPlaceCharacteristicsRepository repository, ICatalogueReader catalogue)
    {
        _repository = repository;
        _catalogue = catalogue;
    }

    public async Task<PlaceAmenitiesDto> HandleAsync(
        SetPlaceAmenitiesCommand command,
        CancellationToken cancellationToken)
    {
        var amenities = command.Amenities.Select(Validate).ToList();

        // The stored group is the catalogue's own spelling, so «Comfort» and «comfort» are one group.
        var groups = _catalogue.GetGroups(CatalogueKind.Amenity).Select(g => g.Key)
            .ToDictionary(k => k, k => k, StringComparer.OrdinalIgnoreCase);
        var own = new List<OwnAmenity>(command.OwnAmenities.Count);
        foreach (var raw in command.OwnAmenities)
        {
            string? group = null;
            if (!string.IsNullOrWhiteSpace(raw.Group) && !groups.TryGetValue(raw.Group.Trim(), out group))
                throw new InvalidOperationException("place.own_amenity_group_unknown");
            own.Add(OwnAmenity.Create(raw.Text, group));
        }

        var characteristics = await _repository
            .GetOrCreateAsync(command.TenantId, cancellationToken)
            .ConfigureAwait(false);

        characteristics.SetAmenities(amenities, own, command.Actor, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return PlaceAmenitiesDto.From(characteristics);
    }

    private PlaceAmenity Validate(PlaceAmenityDto dto)
    {
        if (!_catalogue.TryGet(CatalogueKind.Amenity, dto.Key, out var entry))
            throw new InvalidOperationException("place.amenity_unknown");

        var supplied = (hours: dto.Hours is not null, floor: dto.Floor is not null, choice: dto.Choice is not null,
            shelter: dto.ShelterWhere is not null || dto.ShelterMinutes is not null
                || dto.ShelterOutcome is not null || dto.ShelterNote is not null
                || dto.ShelterTransferAfterMinutes is not null);

        // An entry takes exactly the detail its catalogue kind names, and none otherwise.
        var matches = entry.Detail switch
        {
            CatalogueDetailKind.None => !supplied.hours && !supplied.floor && !supplied.choice && !supplied.shelter,
            CatalogueDetailKind.Hours => !supplied.floor && !supplied.choice && !supplied.shelter,
            CatalogueDetailKind.Floor => !supplied.hours && !supplied.choice && !supplied.shelter,
            CatalogueDetailKind.Choice => !supplied.hours && !supplied.floor && !supplied.shelter,
            CatalogueDetailKind.Shelter => !supplied.hours && !supplied.floor && !supplied.choice,
            _ => false,
        };
        if (!matches)
            throw new InvalidOperationException("place.amenity_detail_mismatch");

        // The stored choice is the catalogue's own spelling of the option.
        var choice = dto.Choice;
        if (entry.Detail == CatalogueDetailKind.Choice && choice is not null)
        {
            choice = (entry.DetailOptions ?? []).FirstOrDefault(o => string.Equals(o, choice.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("place.amenity_choice_unknown");
        }

        // The outcome travels by name; a number or an unknown name is refused, not coerced.
        ShelterAlarmOutcome? outcome = null;
        if (dto.ShelterOutcome is not null)
        {
            if (!Enum.TryParse<ShelterAlarmOutcome>(dto.ShelterOutcome.Trim(), ignoreCase: true, out var parsed)
                || !Enum.IsDefined(parsed)
                || int.TryParse(dto.ShelterOutcome.Trim(), out _))
                throw new InvalidOperationException("place.amenity_shelter_outcome_invalid");
            outcome = parsed;
        }

        return PlaceAmenity.Build(
            entry.Key, dto.Hours, dto.Floor, choice, dto.ShelterWhere, dto.ShelterMinutes, outcome, dto.ShelterNote,
            dto.ShelterTransferAfterMinutes);
    }
}
