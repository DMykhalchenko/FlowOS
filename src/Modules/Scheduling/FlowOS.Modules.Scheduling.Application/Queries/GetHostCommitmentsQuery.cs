// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Host «Актуальне» commitments (#2100): the studio's OWN scheduled events over a window — past held +
// future scheduled, all non-cancelled (not just the forward booking-open ones the «Студія» lens shows).
// Tenant-scoped — a host sees only their studio's events.
public sealed record GetHostCommitmentsQuery(
    TenantId TenantId,
    DateTimeOffset From,
    DateTimeOffset To);

public sealed class GetHostCommitmentsHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly ISubstitutionRequestRepository? _substitutions;

    // `substitutions` is what lets the row say «шукаємо заміну» (D21-S1); a caller with none leaves every row without it.
    public GetHostCommitmentsHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors, ISubstitutionRequestRepository? substitutions = null)
    {
        _slots = slots;
        _instructors = instructors;
        _substitutions = substitutions;
    }

    public async Task<IReadOnlyList<FeedSlotDto>> HandleAsync(
        GetHostCommitmentsQuery query,
        CancellationToken cancellationToken)
    {
        var slots = await _slots
            .GetActiveByTenantAndDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0)
            return [];

        var instructorIds = slots
            .Where(s => s.InstructorId.HasValue)
            .Select(s => s.InstructorId!.Value)
            .Distinct()
            .ToList();

        var instructors = instructorIds.Count > 0
            ? await _instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false)
            : [];
        var instructorMap = instructors.ToDictionary(i => i.Id);
        var seeking = await SubstitutionSeeking.SlotIdsAsync(_substitutions, query.TenantId, slots, cancellationToken).ConfigureAwait(false);

        return slots
            .Select(s =>
            {
                var instructor = s.InstructorId.HasValue && instructorMap.TryGetValue(s.InstructorId.Value, out var inst)
                    ? inst
                    : null;
                return new FeedSlotDto(
                    s.Id.Value,
                    s.Title,
                    s.ScheduledRange.StartUtc,
                    s.ScheduledRange.EndUtc,
                    s.TenantId?.Value,
                    instructor?.DisplayName ?? string.Empty,
                    s.Capacity ?? 0,
                    s.HallId?.Value,
                    instructor?.LinkedActorId?.Value,
                    s.Discipline,
                    s.EventType.ToString(),
                    s.Format.ToString(),
                    s.OriginalStart,
                    s.ResumeAtUtc,
                    s.Status.ToString(),
                    LeaderReplaced: s.LeaderReplaced,
                    SeekingReplacement: seeking.Contains(s.Id),
                    SecondDiscipline: SlotSecondDiscipline.Of(s));
            })
            .OrderBy(s => s.StartUtc)
            .ToList();
    }
}
