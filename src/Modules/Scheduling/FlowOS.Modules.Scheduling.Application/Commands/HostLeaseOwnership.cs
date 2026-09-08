// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-094 rule 2 (#4626) — shared by CreateScheduleSlotCommand and CreateSlotSeriesCommand: a
// practitioner holding a live HostLease grant for this hall, evaluated at the moment of creation, owns
// the resulting slot(s); everyone else defaults to the studio. Read from Scheduling's own projection of
// Leasing's grants, never from Leasing itself: no module in this graph blocks a write on another module
// being reachable, which is why PractitionerAvailability is local too (DEC-098).
internal static class HostLeaseOwnership
{
    // Null, not SlotOwner.Studio(...), when there is no grant: ScheduleSlot.CreateCore is the one place
    // ownership is decided, and letting it apply its own default keeps that true.
    public static async Task<SlotOwner?> ResolveAsync(
        ILeasedHostGrantRepository grants,
        TenantId tenantId,
        HallId hallId,
        PlatformActorId? actorId,
        CancellationToken cancellationToken)
    {
        if (actorId is not { } id)
            return null;

        // The clock is read HERE rather than swept into the row: whether a grant authorises anything is
        // Active plus the moment, and a job that writes that down can disagree with the clock (DEC-098).
        // #4653 — read ONCE and passed to both the query and the decision, so the two cannot answer about
        // different instants; the repository narrows to that window in SQL and AuthorisesAt still decides.
        var now = DateTimeOffset.UtcNow;

        var live = await grants.ListForActorAsync(tenantId, id, now, cancellationToken).ConfigureAwait(false);

        return live.Any(g => g.AuthorisesAt(now, hallId))
            ? SlotOwner.Practitioner(id)
            : null;
    }
}
