// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Places;

namespace FlowOS.Modules.Platform.Application.Places;

public interface IPlaceCharacteristicsRepository
{
    Task<PlaceCharacteristics?> FindAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<PlaceCharacteristics> GetOrCreateAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PlaceCharacteristics>> SearchByDisciplinesAsync(IReadOnlyList<string> disciplineNames, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
