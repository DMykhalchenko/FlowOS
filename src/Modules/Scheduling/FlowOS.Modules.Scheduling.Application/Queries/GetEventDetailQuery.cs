// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Event detail (F2 #1614 / shared with T1): the full view of one slot, resolved cross-tenant by id
// (opened from a platform-scoped feed or a calendar day). Returns null when the slot does not exist.
public sealed record GetEventDetailQuery(ScheduleSlotId SlotId);

public sealed class GetEventDetailHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IHallRepository _halls;

    public GetEventDetailHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors, IHallRepository halls)
    {
        _slots = slots;
        _instructors = instructors;
        _halls = halls;
    }

    public async Task<EventDetailDto?> HandleAsync(GetEventDetailQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(query.SlotId, cancellationToken).ConfigureAwait(false);
        // #7306 — a draft with no time yet has no event page; same answer as for no slot at all.
        if (slot is null || slot.TimeRange is null)
            return null;

        // #2719 — the ACTOR is the person, and a StudioInstructor row is not a person (ADR-0016). This
        // projected slot.InstructorId into a field named InstructorActorId: a studio-instructor row id
        // handed out as if it were a PlatformActorId. It compared unequal to every real actor, so the
        // teacher was offered «Записатися» on the class they were teaching (#2523's instructor branch
        // could never be true), and the attendance roster recorded their part — and the trust signal
        // sealed from it — against a subject that is not a human. LinkedActorId is null until the
        // practitioner links a platform identity (DEC-032); null is the honest answer, not a row id.
        var instructorName = string.Empty;
        PlatformActorId? instructorActorId = null;
        if (slot.InstructorId.HasValue)
        {
            var instructors = await _instructors
                .GetByIdsAsync([slot.InstructorId.Value], cancellationToken)
                .ConfigureAwait(false);
            if (instructors.Count > 0)
            {
                instructorName = instructors[0].DisplayName;
                instructorActorId = instructors[0].LinkedActorId;
            }
        }

        // #2534/#4952 — a tenant-owned class always has a space, so this is a lookup, not a maybe; a
        // venue-less slot (DEC-107/DEC-109) has neither HallId nor TenantId to look up.
        var hall = slot.HallId.HasValue && slot.TenantId.HasValue
            ? await _halls.FindAsync(slot.HallId.Value, slot.TenantId.Value, cancellationToken).ConfigureAwait(false)
            : null;
        var hallName = hall?.Name;

        return new EventDetailDto(
            slot.Id.Value,
            slot.Title,
            slot.ScheduledRange.StartUtc,
            slot.ScheduledRange.EndUtc,
            slot.TenantId?.Value,
            slot.Owner,
            instructorName,
            instructorActorId?.Value,
            slot.Capacity ?? 0,
            slot.Status.ToString(),
            hallName,
            slot.PriceKopecks,
            slot.Discipline,
            slot.Description,
            slot.CoverImageUrl,
            // #3304 — the hall is already loaded for its name, so the fallback photo costs no extra read.
            hall?.PhotoUrl,
            slot.Location,
            slot.EventType.ToString(),
            slot.Format.ToString(),
            slot.OriginalStart,
            slot.ResumeAtUtc,
            slot.EffectiveParts.Count > 1 ? [.. slot.EffectiveParts.Select(p => p.Discipline)] : null,
            slot.AlarmSinceUtc,
            slot.WhatToBring,
            slot.MeetingLink is { } room ? room.Provider.ToString() : null,
            slot.IsConfidential,
            slot.MinBookings);
    }
}
