// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Queries;

public interface IHallRentalRequestRepository
{
    Task<HallRentalRequest?> FindAsync(TenantId landlordTenantId, HallRentalRequestId id, CancellationToken cancellationToken);

    // Serialises the decisions about ONE hall of ONE studio. «No other confirmed request overlaps this window» is a read followed by
    // a write, and two decisions made at the same moment (two teachers under Auto terms, or two clicks) would both read «nothing
    // confirmed» and both confirm. Call this BEFORE the overlap read: it opens the unit of work if there is none and takes a
    // transaction-scoped lock on (studio, hall), held until SaveChangesAsync commits, so the second decision waits and then sees the
    // first. Reentrant for the same unit of work. A provider with no such lock (the in-memory fakes) makes it a no-op.
    Task LockHallAsync(TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken);

    // The lock above opens a transaction that only SaveChangesAsync ends. A decision that fails BEFORE it saves (a refused overlap, a
    // database error) would leave that transaction open on the scoped context, and the next BeginTransaction on it throws (the Scheduling
    // twin took a staging start-up down, flowos-ops#2731; #10203). Ends the transaction the lock opened, without committing; a no-op when
    // it opened none.
    Task ReleaseHallLockAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // The CONFIRMED requests of one hall whose window overlaps [startUtc, endUtc) — what a new confirmation must not clash
    // with. `excludeId` leaves the request being confirmed out of its own comparison.
    Task<IReadOnlyList<HallRentalRequest>> ListConfirmedOverlappingAsync(
        TenantId landlordTenantId, Guid hallId, DateTimeOffset startUtc, DateTimeOffset endUtc,
        HallRentalRequestId? excludeId, CancellationToken cancellationToken);

    // The requester's own PENDING or CONFIRMED request for exactly this window of this hall, if there is one — what makes asking twice one
    // request (#8008). Declined and Cancelled ones do not count: asking again after them is a new request. Read after LockHallAsync, so
    // two asks at the same moment see each other.
    Task<HallRentalRequest?> FindActiveAsync(
        TenantId landlordTenantId, Guid hallId, PlatformActorId requesterActorId, DateTimeOffset startUtc, DateTimeOffset endUtc,
        CancellationToken cancellationToken);

    // The landlord's side: every request for this studio's halls, newest first.
    Task<IReadOnlyList<HallRentalRequest>> ListForLandlordAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    // The requester's side — crosses tenants by construction (a teacher rents from several studios). It is the one read here with no tenant
    // predicate, so its callers are the requester's OWN screen only, and the actor must come from the session, never from a request field.
    Task<IReadOnlyList<HallRentalRequest>> ListForRequesterAsync(PlatformActorId requesterActorId, CancellationToken cancellationToken);

    Task AddAsync(HallRentalRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
