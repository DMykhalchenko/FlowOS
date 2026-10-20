// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

// The kind and the place word travel as their NAMES, like the shelter's outcome: a client never learns an ordinal.
public sealed record PlaceNearbyItemDto(string Kind, int? Metres, string? Place)
{
    public static PlaceNearbyItemDto From(PlaceNearby n) => new(n.Kind.ToString(), n.Metres, n.Place?.ToString());
}

public sealed record PlaceNearbyDto(TenantId TenantId, IReadOnlyList<PlaceNearbyItemDto> Nearby)
{
    public static PlaceNearbyDto From(PlaceCharacteristics c) => new(c.TenantId, c.Nearby.Select(PlaceNearbyItemDto.From).ToList());
}
