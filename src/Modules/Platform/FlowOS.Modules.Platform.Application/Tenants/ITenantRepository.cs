using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

public interface ITenantRepository
{
    Task<Tenant?> FindAsync(TenantId id, CancellationToken cancellationToken);
    Task<Tenant?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
    Task AddAsync(Tenant tenant, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
