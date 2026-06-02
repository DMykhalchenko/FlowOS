using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

public sealed class ClientRepository : IClientRepository
{
    private readonly CrmDbContext _db;

    public ClientRepository(CrmDbContext db) => _db = db;

    public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Clients.FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, cancellationToken);

    public Task AddAsync(Client client, CancellationToken cancellationToken)
    {
        _db.Clients.Add(client);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
