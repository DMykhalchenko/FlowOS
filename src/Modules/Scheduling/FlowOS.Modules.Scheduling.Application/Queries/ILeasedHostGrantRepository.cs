// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface ILeasedHostGrantRepository
{
    // Every grant this actor holds AT this venue, live AT <paramref name="asOfUtc"/>. Both keys are
    // required: a grant is a fact about one studio's space, and an actor leasing hall A from studio X must
    // not be read as authorised in studio Y.
    //
    // #4653 — the instant is a PARAMETER and must not be read inside the implementation. The rent raiser
    // asks about the moment a slot was CREATED, not about now: a redelivered creation whose lease has since
    // lapsed still owes rent under the lease that authorised it, and a repository that substituted its own
    // clock would silently stop charging for exactly those — the receivable disappearing with nothing to
    // show it ever existed. Passing the instant also makes the answer reproducible across a redelivery,
    // which is what makes the charge itself reproducible.
    //
    // What it filters is the WINDOW and the tombstone, never the hall: hall matching (null = every hall the
    // studio holds) stays in <see cref="LeasedHostGrant.AuthorisesAt"/>, which remains the single authority
    // on whether a grant authorises anything. This narrows the read to a bounded set; it does not decide.
    Task<IReadOnlyList<LeasedHostGrant>> ListForActorAsync(
        TenantId tenantId, PlatformActorId granteeActorId, DateTimeOffset asOfUtc, CancellationToken cancellationToken);

    // #7339 — the live grants OF ONE HALL whose window meets [fromUtc, toUtc): what makes an hour of the hall «rented». A grant with no hall (every
    // hall the studio holds) is a standing permission, not an occupation of this hall, and is not returned.
    Task<IReadOnlyList<LeasedHostGrant>> ListForHallAsync(
        TenantId tenantId, HallId hallId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task<LeasedHostGrant?> FindAsync(Guid hostLeaseId, CancellationToken cancellationToken);

    // Adds the grant and saves it, and answers whether THIS call created the row. false means a row under the same
    // lease already existed — a concurrent delivery of the same outbox message got there first (the outbox is at least
    // once, so two drains may hold one message, #7756) — and nothing was written. The caller then reads the existing
    // row and applies its own change to it; it does not fail, because "someone else already did my insert" is the
    // idempotent outcome, not an error.
    Task<bool> TryAddAsync(LeasedHostGrant grant, CancellationToken cancellationToken);

    // #4652 — there is deliberately no Remove. An ended grant is TOMBSTONED, never deleted: deleting it
    // left nothing for a late, retried activation to collide with, and it came back permanently.

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
