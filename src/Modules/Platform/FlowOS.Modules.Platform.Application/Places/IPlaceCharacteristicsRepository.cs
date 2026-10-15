// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

public interface IPlaceCharacteristicsRepository
{
    Task<PlaceCharacteristics?> FindAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<PlaceCharacteristics> GetOrCreateAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlaceCharacteristics>> SearchByDisciplinesAsync(IReadOnlyList<string> disciplineNames, CancellationToken cancellationToken);
    // #7666 / D48-A7 — the tenants whose declared SYSTEM amenities include every one of `amenityKeys` (conditions
    // in one filter combine through «і»). An owner's own amenities are never searched, by decision (D48-A4).
    Task<IReadOnlyList<TenantId>> SearchTenantsByAmenitiesAsync(IReadOnlyList<string> amenityKeys, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
