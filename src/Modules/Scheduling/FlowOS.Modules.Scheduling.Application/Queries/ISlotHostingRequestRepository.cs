// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The target (confirming) studio's side is tenant-scoped; the requester's side crosses tenants by construction
// (a teacher asks several studios). Mirrors IHallRentalRequestRepository — the same request-to-a-foreign-studio
// shape in Leasing.
public interface ISlotHostingRequestRepository
{
    // The studio's side: a single request it is the target of.
    Task<SlotHostingRequest?> FindAsync(TenantId studioTenant, SlotHostingRequestId id, CancellationToken cancellationToken);

    // The studio's «Потребує дії» list — every request addressed to this studio, newest first.
    Task<IReadOnlyList<SlotHostingRequest>> ListForStudioAsync(TenantId studioTenant, CancellationToken cancellationToken);

    // The requester's side — crosses tenants by construction (a teacher requests to host in several studios). The
    // one read here with no tenant predicate, so its callers are the teacher's OWN screen only, and the actor must
    // come from the session, never from a request field.
    Task<IReadOnlyList<SlotHostingRequest>> ListForRequesterAsync(PlatformActorId requesterActorId, CancellationToken cancellationToken);

    // The requester's own live (Pending) request for exactly this proposed slot of this studio, if there is one —
    // what makes asking twice one request. Declined/Cancelled/Expired ones do not count: asking again after them is
    // a new request. One Pending per (studio, teacher, proposed start).
    Task<SlotHostingRequest?> FindActivePendingAsync(
        TenantId studioTenant, PlatformActorId requesterActorId, DateTimeOffset proposedStartUtc, CancellationToken cancellationToken);

    // The sweeper's batch: Pending requests whose deadline (the class start) has passed, oldest first, bounded.
    // Cross-tenant by design — the sweeper runs over every studio.
    Task<IReadOnlyList<SlotHostingRequest>> GetDuePendingAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    Task AddAsync(SlotHostingRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
