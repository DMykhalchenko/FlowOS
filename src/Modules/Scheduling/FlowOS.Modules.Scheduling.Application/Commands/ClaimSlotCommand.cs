// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record ClaimSlotCommand(
    TenantId TenantId,
    ScheduleSlotId SlotId,
    PlatformActorId PractitionerActorId,
    string PractitionerDisplayName);

public sealed class ClaimSlotHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IPractitionerAvailabilityRepository _availability;

    public ClaimSlotHandler(
        IScheduleSlotRepository slots, IStudioInstructorRepository instructors, IPractitionerAvailabilityRepository availability)
    {
        _slots = slots;
        _instructors = instructors;
        _availability = availability;
    }

    public async Task<ScheduleSlotDto> HandleAsync(ClaimSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        // #7306 — a draft with no time yet cannot be claimed: it is not open.
        if (slot.TimeRange is null)
            throw new InvalidOperationException("schedule.slot_not_open_for_claim");

        // #4480 — the practitioner claiming for themselves is the one path here where the actor id is
        // already the command's own parameter, no roster lookup needed.
        await PractitionerAvailabilityGuard
            .EnsureAvailableAsync(_availability, command.PractitionerActorId, slot.ScheduledRange, cancellationToken)
            .ConfigureAwait(false);

        // Resolve-or-create: find an existing StudioInstructor roster entry at this tenant already
        // linked to this practitioner; if none, create one and link it — the claim action itself is
        // the practitioner's consent (DEC-032), same pattern as CRM.Client resolve-or-create on self-booking.
        var linked = await _instructors.GetByLinkedActorIdsAsync([command.PractitionerActorId], cancellationToken).ConfigureAwait(false);
        var instructor = linked.FirstOrDefault(i => i.TenantId == command.TenantId);
        if (instructor is null)
        {
            instructor = StudioInstructor.Create(command.TenantId, command.PractitionerDisplayName);
            instructor.LinkActor(command.PractitionerActorId);
            await _instructors.AddAsync(instructor, cancellationToken).ConfigureAwait(false);
        }

        slot.ClaimByPractitioner(instructor.Id);

        // Both repositories share the same scoped SchedulingDbContext — one SaveChanges persists both mutations.
        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
