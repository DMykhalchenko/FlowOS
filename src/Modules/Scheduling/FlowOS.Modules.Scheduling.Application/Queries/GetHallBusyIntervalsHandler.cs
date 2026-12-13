// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The same two reads as GetHallOccupancyHandler (the slots that overlap the range, the leased grants of the hall) and the same rules for what takes the hall — only the answer is
// the intervals themselves, not hour buckets.
public sealed class GetHallBusyIntervalsHandler
{
    // The longest month: the pickers ask for a month at once, never a day at a time (#7661, D47 §2a).
    public const int MaxDays = 31;

    private readonly IHallRepository _halls;
    private readonly IScheduleSlotRepository _slots;
    private readonly ILeasedHostGrantRepository _grants;

    public GetHallBusyIntervalsHandler(IHallRepository halls, IScheduleSlotRepository slots, ILeasedHostGrantRepository grants)
    {
        _halls = halls;
        _slots = slots;
        _grants = grants;
    }

    public async Task<IReadOnlyList<HallDayBusy>> HandleAsync(GetHallBusyIntervalsQuery query, CancellationToken cancellationToken)
    {
        if (query.Days is < 1 or > MaxDays)
            throw new InvalidOperationException("schedule.occupancy_days_invalid");

        var zone = TimeZoneInfo.FindSystemTimeZoneById(query.TimeZoneId);

        _ = await _halls.FindAsync(query.HallId, query.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        var days = Enumerable.Range(0, query.Days).Select(i => query.FromDate.AddDays(i)).ToList();
        var rangeStart = LocalMidnightUtc(days[0], zone);
        var rangeEnd = LocalMidnightUtc(days[^1].AddDays(1), zone);

        var slots = await _slots
            .GetOverlappingAsync(
                query.TenantId, rangeStart, rangeEnd, query.HallId, instructorId: null,
                excludeSlotId: query.ExcludeSlotId is { } excluded ? new ScheduleSlotId(excluded) : null, cancellationToken)
            .ConfigureAwait(false);
        var grants = await _grants
            .ListForHallAsync(query.TenantId, query.HallId, rangeStart, rangeEnd, cancellationToken)
            .ConfigureAwait(false);

        // A class owned by the studio is its own schedule and carries its name; one owned by a person is the renter's, in a hall they have the use of, and is not named. Of the grants only
        // a rental window takes its hours (#7918): a standing grant is leave to create classes, and the classes it leads to are the slots above.
        var all = slots
            .Select(s => s.Owner.Kind == SlotOwnerKind.Studio
                ? new HallBusyInterval(s.ScheduledRange.StartUtc, s.ScheduledRange.EndUtc, HallBusyKind.OwnSchedule, s.Title)
                : new HallBusyInterval(s.ScheduledRange.StartUtc, s.ScheduledRange.EndUtc, HallBusyKind.Rented, null))
            .Concat(grants.Where(g => g.ForRentalWindow).Select(g => new HallBusyInterval(g.EffectiveFromUtc, g.EffectiveToUtc, HallBusyKind.Rented, null)))
            .ToList();

        return [.. days.Select(day => DayOf(day, zone, all))];
    }

    private static HallDayBusy DayOf(DateOnly day, TimeZoneInfo zone, List<HallBusyInterval> all)
    {
        var dayStart = LocalMidnightUtc(day, zone);
        var dayEnd = LocalMidnightUtc(day.AddDays(1), zone);

        var clipped = all
            .Where(i => i.StartUtc < dayEnd && dayStart < i.EndUtc)
            .Select(i => i with { StartUtc = i.StartUtc < dayStart ? dayStart : i.StartUtc, EndUtc = i.EndUtc > dayEnd ? dayEnd : i.EndUtc })
            .OrderBy(i => i.StartUtc)
            .ThenBy(i => i.EndUtc)
            .ThenBy(i => i.Kind)
            .ToList();

        return new HallDayBusy(day, clipped);
    }

    // Midnight of a local day as an instant; a zone with no midnight on that date (a DST gap at 00:00) starts at the first valid time.
    private static DateTimeOffset LocalMidnightUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(30);

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
