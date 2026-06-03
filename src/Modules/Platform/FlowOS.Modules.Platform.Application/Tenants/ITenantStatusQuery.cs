using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

public interface ITenantStatusQuery
{
    Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken);
}
