// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

public interface IClientInvitationRepository
{
    // Deliberately NOT tenant-scoped, and the only read in CRM that isn't. The person holding the token has
    // no session and no tenant — the token is what tells us which studio they were invited to. Scoping this
    // by tenant would require knowing the answer before asking the question. Safe precisely because the token
    // is 256 bits of cryptographic randomness (InvitationToken), i.e. the credential itself.
    Task<ClientInvitation?> FindByTokenAsync(InvitationToken token, CancellationToken cancellationToken);

    // The live invitation for a client, if any — what the client card asks before offering to invite again.
    Task<ClientInvitation?> FindPendingForClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);

    Task AddAsync(ClientInvitation invitation, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
