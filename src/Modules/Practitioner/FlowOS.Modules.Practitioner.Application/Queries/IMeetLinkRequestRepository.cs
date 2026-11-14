// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IMeetLinkRequestRepository
{
    Task<MeetLinkRequest?> FindBySessionAsync(TenantId? tenantId, Guid sessionId, CancellationToken cancellationToken);

    // Pending requests, oldest first, for the worker's sweep.
    Task<IReadOnlyList<MeetLinkRequest>> GetPendingAsync(int limit, CancellationToken cancellationToken);

    Task AddAsync(MeetLinkRequest request, CancellationToken cancellationToken);

    // A fulfilled wish is deleted: it held the actor's id and nothing else worth keeping once the link is on the class.
    Task RemoveAsync(MeetLinkRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
