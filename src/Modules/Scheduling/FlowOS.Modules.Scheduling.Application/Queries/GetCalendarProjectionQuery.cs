// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #6765 — IncludeByInvitation is false for the public booking calendar (the default, so a new public
// caller cannot leak one by omission) and true for the staff calendar, which must show the studio its own
// by-invitation sessions.
public sealed record GetCalendarProjectionQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To, bool IncludeByInvitation = false);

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
            .Where(s => query.IncludeByInvitation || !s.ByInvitation)
            .GroupBy(s => s.ScheduledRange.StartUtc.Date)
            .OrderBy(g => g.Key)
            .Select(g => new CalendarDayDto(
                DateOnly.FromDateTime(g.Key),
                g.Select(s => ScheduleSlotDto.From(s)).ToList()))
            .ToList();
    }
}

public sealed record CalendarDayDto(DateOnly Date, IReadOnlyList<ScheduleSlotDto> Slots);
