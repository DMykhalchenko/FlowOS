// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #6294 — the slots behind the Teacher facet's «Бронювання»/«Черга»: every class starting in [From, To],
// ANY status, that the teacher OWNS (venue-less, hoteling) or LEADS inside a studio (owner ruling on #6294
// Q1: the union, never the studio's whole book). The counterpart of GetTenantSlotsInWindowQuery, which
// answers the same question for the Host facet by tenant.
public sealed record GetTeacherSlotsInWindowQuery(PlatformActorId TeacherActorId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTeacherSlotsInWindowQueryHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;

    public GetTeacherSlotsInWindowQueryHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _instructors = instructors;
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        GetTeacherSlotsInWindowQuery query, CancellationToken cancellationToken)
    {
        var roster = await _instructors
            .GetByLinkedActorIdsAsync([query.TeacherActorId], cancellationToken)
            .ConfigureAwait(false);

        // A draft of a request to a foreign studio (DEC-373) is not a class of hers yet: «Календар» draws it from GetMyHostingRequestsHandler (#8266), and a second row here would show it twice.
        var slots = (await _slots
            .GetOwnedOrLedInWindowAsync(query.TeacherActorId, [.. roster.Select(i => i.Id)], query.From, query.To, cancellationToken)
            .ConfigureAwait(false))
            .Where(s => !s.IsHostingRequestDraft)
            .ToList();

        // #6314 — a led slot's instructor IS one of the teacher's own roster entries, already in hand, so the
        // name costs no extra read; an owned (venue-less) slot has no roster instructor and stays unnamed.
        var rosterById = roster.ToDictionary(i => i.Id);
        return slots
            .Select(s =>
            {
                var dto = ScheduleSlotDto.From(s);
                return s.InstructorId is { } id && rosterById.TryGetValue(id, out var instructor)
                    ? dto with { InstructorDisplayName = instructor.DisplayName, InstructorActorId = instructor.LinkedActorId?.Value }
                    : dto;
            })
            .ToList();
    }
}
