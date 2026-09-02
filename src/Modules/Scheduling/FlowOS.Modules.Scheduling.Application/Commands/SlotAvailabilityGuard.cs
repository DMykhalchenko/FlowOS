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

        var overlapping = await repository
            .GetOverlappingAsync(tenantId.Value, startUtc, endUtc, hallId, instructorId, excludeSlotId, cancellationToken)
            .ConfigureAwait(false);

        if (overlapping.Count == 0)
            return;

        if (overlapping.Any(s => s.HallId == hallId))
            throw new InvalidOperationException(DomainErrorCodes.Schedule.HallUnavailable);

        throw new InvalidOperationException(DomainErrorCodes.Schedule.InstructorUnavailable);
    }
}
