// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #4480 — enforces #4479's Availability model at the two creation points that assign a practitioner to a
// session: ClaimSlotHandler (self-claim, DEC-031/#1904) and UpdateScheduleSlotHandler's instructor
// reassignment (admin substitution). Deliberately NOT wired into CreateScheduleSlotCommand/
// CreateSlotSeriesCommand/MaterialiseRecurringSlotsCommand: those set InstructorId inline in
// ScheduleSlot.CreateCore, not through AssignInstructor, and the issue names only the two claim/assign
// points as candidates — extending initial-create-time assignment is a follow-up, not this Feature's scope.
//
// Block, not warning: every existing guard on this aggregate (HallUnavailable, InstructorUnavailable,
// SlotAlreadyClaimed) is a hard refusal with no override path, and this Feature adds no new
// confirm-and-override UI/command — a warning with nothing to warn INTO would be indistinguishable from
// silently allowing the double-booking it exists to prevent.
//
// Separate from SlotAvailabilityGuard (instructor double-booked against another ScheduleSlot): this reads
// a different aggregate (PractitionerAvailability, #4479) entirely, so it is its own type rather than a
// branch of that guard.
internal static class PractitionerAvailabilityGuard
{
    public static async Task EnsureAvailableAsync(
        IPractitionerAvailabilityRepository availabilityRepository,
        PlatformActorId? practitionerActorId,
        TimeRange timeRange,
        CancellationToken cancellationToken)
    {
        // No linked platform actor (an unregistered/placeholder StudioInstructor, DEC-031) — no personal
        // calendar exists to check against, so there is nothing to enforce.
        if (practitionerActorId is not { } actorId)
            return;

        var availability = await availabilityRepository.GetByActorAsync(actorId, cancellationToken).ConfigureAwait(false);

        // Tenant isolation (epic acceptance criterion 4): Overlaps returns a bare bool — the studio
        // attempting this assignment never receives the Unavailable range itself, only this refusal.
        if (availability is not null && availability.Overlaps(timeRange))
            throw new InvalidOperationException(DomainErrorCodes.Schedule.PractitionerCalendarUnavailable);
    }
}
