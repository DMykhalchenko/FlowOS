// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetHostCalendarQuery(TenantId TenantId, DateOnly Date);

public sealed class GetHostCalendarHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IHallRepository _halls;
    private readonly IStudioInstructorRepository _instructors;

    public GetHostCalendarHandler(
        IScheduleSlotRepository slots,
        IHallRepository halls,
        IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _halls = halls;
        _instructors = instructors;
    }

    public async Task<HostCalendarDayDto> HandleAsync(GetHostCalendarQuery query, CancellationToken cancellationToken)
    {
        var from = query.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = query.Date.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);

        var slots = await _slots
            .GetActiveByTenantAndDateRangeAsync(query.TenantId, from, to, cancellationToken)
            .ConfigureAwait(false);

        var halls = await _halls.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var hallMap = halls.ToDictionary(h => h.Id.Value, h => h.Name);

        var instructorIds = slots
            .Where(s => s.InstructorId.HasValue)
            .Select(s => s.InstructorId!.Value)
            .Distinct()
            .ToList();

        var instructorMap = instructorIds.Count > 0
            ? (await _instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false))
              .ToDictionary(i => i.Id)
            : new Dictionary<Domain.ValueObjects.StudioInstructorId, Domain.Entities.StudioInstructor>();

        // #2534 — every class has a space, so there is no "no hall" lane any more: the day is a set of
        // spaces, each with its timetable. The lane that used to collect placeless classes had no meaning
        // for a host anyway ("where is this happening?" — nowhere).
        var lanes = slots
            .GroupBy(s => s.HallId.Value)
            .OrderBy(g => hallMap.GetValueOrDefault(g.Key) ?? string.Empty)
            .Select(g => new HostCalendarLaneDto(
                g.Key,
                hallMap.GetValueOrDefault(g.Key),
                g.OrderBy(s => s.TimeRange.StartUtc)
                 .Select(s => new HostCalendarSlotDto(
                     s.Id.Value,
                     s.Title,
                     s.TimeRange.StartUtc,
                     s.TimeRange.EndUtc,
                     s.Capacity,
                     s.Status.ToString(),
                     s.HallId.Value,
                     s.InstructorId.HasValue && instructorMap.TryGetValue(s.InstructorId.Value, out var inst)
                         ? inst.DisplayName
                         : null))
                 .ToList()))
            .ToList();

        return new HostCalendarDayDto(query.Date, lanes, halls.Select(HallDto.From).ToList());
    }
}

public sealed record HostCalendarDayDto(
    DateOnly Date,
    IReadOnlyList<HostCalendarLaneDto> Lanes,
    IReadOnlyList<HallDto> AllHalls);

public sealed record HostCalendarLaneDto(
    Guid? HallId,
    string? HallName,
    IReadOnlyList<HostCalendarSlotDto> Slots);

public sealed record HostCalendarSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string Status,
    Guid? HallId,
    string? InstructorName);
