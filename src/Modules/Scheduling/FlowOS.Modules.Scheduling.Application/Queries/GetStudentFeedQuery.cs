// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Student Feed (#1297, DEC-031/033): surfaces upcoming slots whose instructor is linked to a teacher
// the student follows. Cross-tenant by design — the relationship graph is platform-scoped.
public sealed record GetStudentFeedQuery(
    IReadOnlyList<PlatformActorId> TeacherActorIds,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetStudentFeedHandler
{
    private readonly IStudioInstructorRepository _instructors;
    private readonly IScheduleSlotRepository _slots;

    public GetStudentFeedHandler(IStudioInstructorRepository instructors, IScheduleSlotRepository slots)
    {
        _instructors = instructors;
        _slots = slots;
    }

    public async Task<IReadOnlyList<StudentFeedSlotDto>> HandleAsync(
        GetStudentFeedQuery query,
        CancellationToken cancellationToken)
    {
        if (query.TeacherActorIds.Count == 0)
            return [];

        var instructors = await _instructors
            .GetByLinkedActorIdsAsync(query.TeacherActorIds, cancellationToken)
            .ConfigureAwait(false);

        if (instructors.Count == 0)
            return [];

        var instructorIds = instructors.Select(i => i.Id).ToList();
        // #6765 — following a teacher does not put their by-invitation sessions in your feed; the person
        // one was created for reaches it through their own booking.
        var slots = (await _slots
            .GetBookingOpenByInstructorIdsAsync(instructorIds, query.From, query.To, cancellationToken)
            .ConfigureAwait(false)).Where(s => !s.ByInvitation).ToList();

        var instructorMap = instructors.ToDictionary(i => i.Id);

        return slots
            .Select(s =>
            {
                var instructor = s.InstructorId.HasValue && instructorMap.TryGetValue(s.InstructorId.Value, out var inst) ? inst : null;
                return new StudentFeedSlotDto(
                    s.Id.Value,
                    s.Title,
                    s.ScheduledRange.StartUtc,
                    s.ScheduledRange.EndUtc,
                    s.TenantId?.Value,
                    instructor?.DisplayName ?? string.Empty,
                    s.Capacity ?? 0,
                    instructor?.LinkedActorId?.Value,
                    s.Discipline);
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}

public sealed record StudentFeedSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    // #4952 — nullable: a venue-less slot has none.
    Guid? TenantId,
    string InstructorDisplayName,
    int CapacityTotal,
    // #5597 — WHO is teaching, so the Web layer can resolve their face. The DTO named the instructor and
    // gave no way to look them up, which is why «Обране» drew a monogram for a teacher whose photo the
    // discovery feed one cell away renders. Trailing-optional so existing positional construction (tests
    // included) is unchanged; FeedSlotDto carries the same field under the same name.
    Guid? InstructorActorId = null,
    // #6139 — the CLASS's own discipline taxonomy slug, mirroring FeedSlotDto.Discipline: the row's
    // accent must come from the class being shown, not from the teacher's own disciplines.
    string? Discipline = null);
