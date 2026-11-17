// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record PlaceAmenityDto(
    string Key,
    int? Hours,
    int? Floor,
    string? Choice,
    string? ShelterWhere,
    int? ShelterMinutes,
    string? ShelterOutcome,
    string? ShelterNote,
    int? ShelterTransferAfterMinutes = null)
{
    public static PlaceAmenityDto From(PlaceAmenity a) =>
        new(a.Key, a.Hours, a.Floor, a.Choice, a.ShelterWhere, a.ShelterMinutes,
            a.ShelterOutcome?.ToString(), a.ShelterNote, a.ShelterTransferAfterMinutes);
}

public sealed record OwnAmenityDto(string Text, string? Group)
{
    public static OwnAmenityDto From(OwnAmenity a) => new(a.Text, a.Group);
}

public sealed record PlaceAmenitiesDto(
    TenantId TenantId,
    IReadOnlyList<PlaceAmenityDto> Amenities,
    IReadOnlyList<OwnAmenityDto> OwnAmenities,
    IReadOnlyList<string>? UnderNameKeys = null)
{
    public static PlaceAmenitiesDto From(PlaceCharacteristics c) => new(
        c.TenantId,
        c.Amenities.Select(PlaceAmenityDto.From).ToList(),
        c.OwnAmenities.Select(OwnAmenityDto.From).ToList(),
        c.UnderNameKeys.ToList());
}
