// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The read behind the «Заняття» feed cell (#2532, epic #2473): every slot of the tenant starting in
// [From, To], ANY status — DRAFTS INCLUDED, which is the whole point. The studio's existing «Студія» cell
// shows only booking-open slots that have an instructor, so a draft class is invisible in the feed
// entirely: it exists, it has a time, and it is on nobody's screen. Status marks the row; it does not
// select which rows exist.
public sealed record GetTenantSlotsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantSlotsInWindowQueryHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IStudioInstructorRepository _instructors;

    public GetTenantSlotsInWindowQueryHandler(IScheduleSlotRepository repository, IStudioInstructorRepository instructors)
    {
        _repository = repository;
        _instructors = instructors;
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> HandleAsync(
        GetTenantSlotsInWindowQuery query, CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0) return [];

        // #5698 — batched, mirroring GetHostFeedHandler: one roster read for the whole window, not one
        // per slot.
        var instructorIds = slots.Where(s => s.InstructorId.HasValue).Select(s => s.InstructorId!.Value).Distinct().ToList();
        var instructors = instructorIds.Count > 0
            ? await _instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false)
            : [];
        var instructorMap = instructors.ToDictionary(i => i.Id);

        return slots
            .Select(s =>
            {
                var dto = ScheduleSlotDto.From(s);
                var instructor = s.InstructorId.HasValue && instructorMap.TryGetValue(s.InstructorId.Value, out var inst) ? inst : null;
                return dto with
                {
                    InstructorDisplayName = instructor?.DisplayName ?? string.Empty,
                    InstructorActorId = instructor?.LinkedActorId?.Value,
                };
            })
            .ToList();
    }
}
