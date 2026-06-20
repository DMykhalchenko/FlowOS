using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

public interface IClientRepository
{
    Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);
    Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken cancellationToken);
    Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken cancellationToken);
    Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken cancellationToken);
    Task AddAsync(Client client, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
