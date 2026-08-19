// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

public sealed record PlaceCharacteristicsDto(TenantId TenantId, IReadOnlyList<string> DisciplinesWelcomed)
{
    public static PlaceCharacteristicsDto From(PlaceCharacteristics c)
        => new(c.TenantId, c.DisciplinesWelcomed);
}
