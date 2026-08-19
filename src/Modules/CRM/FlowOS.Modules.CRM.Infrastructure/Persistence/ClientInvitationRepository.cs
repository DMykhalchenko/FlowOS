// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

public sealed class ClientInvitationRepository : IClientInvitationRepository
{
    private readonly CrmDbContext _db;

    public ClientInvitationRepository(CrmDbContext db) => _db = db;

    public Task<ClientInvitation?> FindByTokenAsync(InvitationToken token, CancellationToken cancellationToken)
        => _db.ClientInvitations.FirstOrDefaultAsync(i => i.Token == token, cancellationToken);

    public Task<ClientInvitation?> FindPendingForClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => _db.ClientInvitations
            .Where(i => i.TenantId == tenantId
                     && i.ClientId == clientId
                     && i.Status == ClientInvitationStatus.Pending)
            .OrderByDescending(i => i.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(ClientInvitation invitation, CancellationToken cancellationToken)
        => await _db.ClientInvitations.AddAsync(invitation, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
