// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetCalendarProjectionQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetCalendarProjectionHandler
{
    private readonly IScheduleSlotRepository _repository;

    public GetCalendarProjectionHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<CalendarDayDto>> HandleAsync(
        GetCalendarProjectionQuery query,
        CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return slots
            .GroupBy(s => s.TimeRange.StartUtc.Date)
            .OrderBy(g => g.Key)
            .Select(g => new CalendarDayDto(
                DateOnly.FromDateTime(g.Key),
                g.Select(s => ScheduleSlotDto.From(s)).ToList()))
            .ToList();
    }
}

public sealed record CalendarDayDto(DateOnly Date, IReadOnlyList<ScheduleSlotDto> Slots);
