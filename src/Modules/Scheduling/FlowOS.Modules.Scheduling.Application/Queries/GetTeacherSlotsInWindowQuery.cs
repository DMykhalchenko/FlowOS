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

        var slots = await _slots
            .GetOwnedOrLedInWindowAsync(query.TeacherActorId, [.. roster.Select(i => i.Id)], query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return slots.Select(ScheduleSlotDto.From).ToList();
    }
}
