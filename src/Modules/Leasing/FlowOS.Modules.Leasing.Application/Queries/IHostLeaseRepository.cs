// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.HostLeases;

namespace FlowOS.Modules.Leasing.Application.Queries;

public interface IHostLeaseRepository
{
    Task<HostLease?> FindAsync(TenantId tenantId, HostLeaseId id, CancellationToken cancellationToken);

    // The grantee's own view, across every venue that has offered them space — so it is keyed on the
    // actor and NOT on a tenant. A practitioner leasing from three studios is the normal case.
    Task<IReadOnlyList<HostLease>> ListForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<HostLease>> ListForStudioAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The «Оренда» ring cell's count (#5942): offers this studio has made that NOBODY HAS ANSWERED yet —
    // `Proposed`, the one state a lease leaves on its own only when someone acts. Active, Declined,
    // Withdrawn and Ended are settled, so counting the whole grant list would give the cell the venue's
    // lease history as a digit, which stands still (the raw-group-size number #3995 declined).
    //
    // A COUNT, never a load: ListForStudioAsync resolves hall and grantee names per row, and the ring
    // must not pay for that on every render to show one number.
    Task<int> CountProposedForStudioAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The «Оренда залів» ring badge (#5953) — the GRANTEE's mirror of the count above: offers awaiting
    // THIS practitioner's own answer. Keyed on the actor and NOT on a tenant, like ListForGranteeAsync:
    // the party that must answer may have no tenant at all, and a tenant filter would count nothing for
    // exactly the reader who most needs the number.
    //
    // A COUNT, never a load, for the same reason as the studio's: ListForGranteeAsync resolves a studio
    // name and a hall dictionary per tenant, which the ring must not pay for to show one number.
    Task<int> CountProposedForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken);

    Task AddAsync(HostLease lease, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
