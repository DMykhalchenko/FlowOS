// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Invitations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IInstructorInvitationRepository
{
    Task<InstructorInvitation?> FindAsync(InstructorInvitationId id, TenantId tenantId, CancellationToken cancellationToken);

    // Across tenants on purpose: the person holding the token is anonymous and the tenant is not known
    // until the token resolves (same reasoning as CRM's invitation by token).
    Task<InstructorInvitation?> FindByTokenAsync(InstructorInvitationToken token, CancellationToken cancellationToken);

    // The one invitation of a placeholder that is not finished: a repeat reuses it instead of piling up
    // rows, so "the invitation" of an instructor is always a single answer.
    Task<InstructorInvitation?> FindOpenByTargetAsync(TenantId tenantId, Guid targetStudioInstructorId, CancellationToken cancellationToken);

    // #7443 — the placeholders with an invitation still waiting for an answer (pending and not expired): the «запрошення надіслано · чекає» line of the leaders list.
    Task<IReadOnlyList<Guid>> GetPendingTargetsAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task AddAsync(InstructorInvitation invitation, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
