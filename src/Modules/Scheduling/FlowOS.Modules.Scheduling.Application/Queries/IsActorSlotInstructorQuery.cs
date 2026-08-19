// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #3006 — "is this person the one teaching this class?", asked by every booking entry point before it
// creates a Booking. It lives here because only Scheduling can answer it: Booking must not reference this
// module, so the domain takes the answer as a boolean and decides what it means.
//
// The comparison is actor-to-actor. A StudioInstructor row is not a person (ADR-0016) and its
// LinkedActorId is null until the practitioner links a platform identity (DEC-032) — so an UNLINKED
// instructor row answers false, which is the honest answer: there is no known person to refuse. #2719 is
// the cautionary case for getting this wrong in the other direction — it compared a roster row id against
// an actor id, which is never equal, so the rule it guarded could never fire.
public sealed record IsActorSlotInstructorQuery(ScheduleSlotId SlotId, PlatformActorId ActorId);

public sealed class IsActorSlotInstructorHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;

    public IsActorSlotInstructorHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _instructors = instructors;
    }

    public async Task<bool> HandleAsync(IsActorSlotInstructorQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(query.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot?.InstructorId is not { } instructorId)
            return false;

        var instructors = await _instructors
            .GetByIdsAsync([instructorId], cancellationToken)
            .ConfigureAwait(false);

        return instructors.Count > 0 && instructors[0].LinkedActorId == query.ActorId;
    }
}
