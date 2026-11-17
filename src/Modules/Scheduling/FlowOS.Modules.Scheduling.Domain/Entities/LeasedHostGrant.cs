// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Entities;

// #4626 / DEC-098 — Scheduling's OWN copy of "this actor may create events here", kept current by an
// outbox handler in Web from Leasing's HostLeaseActivated / HostLeaseEnded.
//
// A projection, not an aggregate: it decides nothing and enforces no invariant of its own. Leasing owns
// the grant, its consent and its lifecycle; this row exists so that creating a slot never has to ask
// another module a question live. That is the same discipline PractitionerAvailability already follows,
// and DEC-098 chose it over a synchronous cross-module read for the reason that precedent gives — no
// module in the graph blocks a write on another module being reachable.
//
// It carries the lease's id as its key, so a redelivered HostLeaseActivated updates the one row rather
// than adding a second, and a HostLeaseEnded can find exactly what to remove.
public sealed class LeasedHostGrant : ITenantOwned
{
    public Guid HostLeaseId { get; private set; }
    public TenantId TenantId { get; private set; }
    public PlatformActorId GranteeActorId { get; private set; }

    // Null = every hall the studio holds. Here it IS Scheduling's own HallId: the value arrives from
    // Leasing as an opaque Guid and this module is the one entitled to say what it means.
    public HallId? HallId { get; private set; }

    // #4647 / DEC-098 — what one rented occurrence under this grant costs, copied from the activation
    // event. It lives on the projection rather than being read from Leasing when a charge is raised, for
    // the same reason the window does: the raiser must not have to reach into another module at drain
    // time, and DEC-098 fixes the rate as of the grant, not as of the moment someone looks.
    public long RateKopecks { get; private set; }

    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public DateTimeOffset EffectiveToUtc { get; private set; }
    public DateTimeOffset ProjectedAtUtc { get; private set; }

    // #7918 / DEC-362 — true when the window is a confirmed hall RENTAL, whose hours are taken; false for a standing grant, which only lets
    // the grantee create classes inside it and so takes no hour of the hall by itself. The occupancy read paints only the former — before
    // this, a month of leave to create classes showed the hall «Rented» for the whole month. Copied from HostLeaseActivated, like the rate.
    public bool ForRentalWindow { get; private set; }

    // #4652 — set when HostLeaseEnded arrived. The row is kept as a TOMBSTONE rather than deleted,
    // because deleting it left nothing for a late activation to collide with: OutboxDrainer continues
    // past a failed message, so an activation that threw once and is retried AFTER its own ending has
    // drained would re-Add the grant, and no event would remain that could ever remove it again. Ended
    // is terminal on the aggregate (HostLease.End refuses anything but Proposed/Active), so a row that
    // has reached this state can never legitimately authorise anything again.
    public DateTimeOffset? EndedAtUtc { get; private set; }

    // Required by EF Core for materialization.
    private LeasedHostGrant() { }

    private LeasedHostGrant(
        Guid hostLeaseId,
        TenantId tenantId,
        PlatformActorId granteeActorId,
        HallId? hallId,
        long rateKopecks,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        DateTimeOffset projectedAtUtc,
        bool forRentalWindow)
    {
        HostLeaseId = hostLeaseId;
        TenantId = tenantId;
        GranteeActorId = granteeActorId;
        HallId = hallId;
        RateKopecks = rateKopecks;
        EffectiveFromUtc = effectiveFromUtc;
        EffectiveToUtc = effectiveToUtc;
        ProjectedAtUtc = projectedAtUtc;
        ForRentalWindow = forRentalWindow;
    }

    // forRentalWindow defaults to true: a caller that does not say is read as «the hours are taken», the side that cannot double-book a hall.
    public static LeasedHostGrant Project(
        Guid hostLeaseId,
        TenantId tenantId,
        PlatformActorId granteeActorId,
        HallId? hallId,
        long rateKopecks,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        DateTimeOffset projectedAtUtc,
        bool forRentalWindow = true)
        => new(hostLeaseId, tenantId, granteeActorId, hallId, rateKopecks, effectiveFromUtc, effectiveToUtc, projectedAtUtc, forRentalWindow);

    // #4652 — the ending, recorded rather than deleted. Idempotent: a redelivered ending must leave the
    // row saying the same thing, and must not move the moment it says the lease ended.
    public void MarkEnded(DateTimeOffset endedAtUtc)
    {
        EndedAtUtc ??= endedAtUtc;
    }

    // A grant that has ended, projected for the first time by the ENDING itself — the case where the
    // activation never landed (it threw, and its retry is still ahead of us). It carries no window and no
    // rate because the ending event holds neither; it does not need them, since an ended grant authorises
    // nothing whatever it is asked. Its whole job is to be FOUND by that retry.
    public static LeasedHostGrant Tombstone(
        Guid hostLeaseId,
        TenantId tenantId,
        PlatformActorId granteeActorId,
        HallId? hallId,
        DateTimeOffset endedAtUtc)
    {
        var grant = new LeasedHostGrant(
            hostLeaseId, tenantId, granteeActorId, hallId, rateKopecks: 0, endedAtUtc, endedAtUtc, endedAtUtc, forRentalWindow: false);
        grant.EndedAtUtc = endedAtUtc;
        return grant;
    }

    // Idempotent re-projection: the outbox delivers at least once, so the same activation may arrive
    // twice and must leave one row saying the same thing.
    public void Refresh(
        HallId? hallId, long rateKopecks, DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, DateTimeOffset projectedAtUtc,
        bool forRentalWindow = true)
    {
        ForRentalWindow = forRentalWindow;
        HallId = hallId;
        RateKopecks = rateKopecks;
        EffectiveFromUtc = effectiveFromUtc;
        EffectiveToUtc = effectiveToUtc;
        ProjectedAtUtc = projectedAtUtc;
    }

    // The whole question this projection exists to answer. Expiry is read here rather than swept by a
    // job, for the reason DEC-098 gives: a job that flips state on a clock can disagree with the clock.
    public bool AuthorisesAt(DateTimeOffset nowUtc, HallId? hallId) =>
        // #4652 — an ended lease authorises nothing, at any instant. Deliberately NOT "ended before
        // nowUtc": the ending is a fact about the GRANT, not a second window, and answering "it was
        // authorised back then" would resurrect the very authorisation this tombstone exists to revoke.
        EndedAtUtc is null
        && nowUtc >= EffectiveFromUtc
        && nowUtc < EffectiveToUtc
        && (HallId is null || HallId == hallId);
}
