// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #3352 — shared by every path that fixes a slot's (hall, instructor, time): standalone create, series
// create, edit, and recurring materialisation. A hall or instructor already committed to another
// non-cancelled, overlapping class refuses the write rather than silently double-booking it. Hall takes
// priority when both conflict, since it is the more concrete resource (a room can only hold one class;
// an instructor conflict is the same rule applied to a person).
internal static class SlotAvailabilityGuard
{
    public static async Task EnsureAvailableAsync(
        IScheduleSlotRepository repository,
        TenantId? tenantId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        HallId? hallId,
        StudioInstructorId? instructorId,
        ScheduleSlotId? excludeSlotId,
        CancellationToken cancellationToken)
    {
        // #4952 — venue-less double-booking guard is a known gap, tracked separately, not this issue's
        // scope: a tenant-less slot has no (tenant, hall) pair to query overlaps by.
        if (tenantId is null)
            return;

        // ADR-0029 / #8799 — the read below and the write the caller makes next are one decision about this hall; Leasing confirms
        // rentals of the same hall under the same lock, so a class and a rental cannot both take the window.
        if (hallId is { } lockedHall)
            await repository.LockHallWindowAsync(tenantId.Value, lockedHall, cancellationToken).ConfigureAwait(false);

        var overlapping = await repository
            .GetOverlappingAsync(tenantId.Value, startUtc, endUtc, hallId, instructorId, excludeSlotId, cancellationToken)
            .ConfigureAwait(false);

        if (overlapping.Count == 0)
            return;

        // #6978 — an online class has no hall, so "same (null) hall" is no conflict: a named instructor is the
        // only resource it can clash on. A slot with NEITHER hall nor instructor keeps the old reading (the
        // repository's third arm matched it on that signal alone) so an off-site pair still refuses as before.
        var hallConflict = hallId is not null
            ? overlapping.Any(s => s.HallId == hallId)
            : instructorId is null;

        if (hallConflict)
            throw new InvalidOperationException(DomainErrorCodes.Schedule.HallUnavailable);

        throw new InvalidOperationException(DomainErrorCodes.Schedule.InstructorUnavailable);
    }
}
