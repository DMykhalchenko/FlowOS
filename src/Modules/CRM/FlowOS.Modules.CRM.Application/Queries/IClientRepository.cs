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

    // Resolve a known SET of clients in one round-trip (#2506). A caller holding N client ids — a feed
    // cell projecting another module's rows, which carry a ClientId but never a name — would otherwise
    // issue N FindAsync calls, i.e. N queries on a circuit-scoped DbContext.
    Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken cancellationToken);
    Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken cancellationToken);
    Task AddAsync(Client client, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
