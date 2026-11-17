// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// What one hour of a hall is (DEC-228 item 3, D18-H3). Ordinals are not persisted; the order is the priority when two things cover the
// same hour: the studio's own class wins over a rented window («Обидва» mode), a rented one over nothing.
public enum HallHourKind
{
    Free = 0,
    OwnSchedule = 1,
    Rented = 2,

    // The hour cannot be asked for: it is outside the hours the studio lets the hall (DEC-362 B-2) or it has already begun. Not free and
    // not busy, so it is counted in neither total.
    NotOffered = 3,
}

public sealed record HallHour(DateTimeOffset StartUtc, HallHourKind Kind);

public sealed record HallDayOccupancy(DateOnly Date, IReadOnlyList<HallHour> Hours, int FreeHours);

// The span of a local day, in whole minutes from its midnight, in which the hall is let. The caller (Web) reads it from Leasing's rental
// terms; Scheduling does not know Leasing and takes it as data.
public readonly record struct OfferedSpan(int FromMinutes, int ToMinutes);

// OfferedHours: null = every hour of every day is offered; a day absent from the map is not offered at all.
// NowUtc is a parameter, never read inside (#4653): hours that have begun are NotOffered, and the answer must be reproducible.
public sealed record GetHallOccupancyQuery(
    TenantId TenantId,
    HallId HallId,
    DateOnly FromDate,
    int Days,
    string TimeZoneId,
    DateTimeOffset NowUtc,
    IReadOnlyDictionary<DayOfWeek, OfferedSpan>? OfferedHours = null);

public sealed class GetHallOccupancyHandler
{
    public const int MaxDays = 14;

    private readonly IHallRepository _halls;
    private readonly IScheduleSlotRepository _slots;
    private readonly ILeasedHostGrantRepository _grants;

    public GetHallOccupancyHandler(IHallRepository halls, IScheduleSlotRepository slots, ILeasedHostGrantRepository grants)
    {
        _halls = halls;
        _slots = slots;
        _grants = grants;
    }

    public async Task<IReadOnlyList<HallDayOccupancy>> HandleAsync(GetHallOccupancyQuery query, CancellationToken cancellationToken)
    {
        if (query.Days is < 1 or > MaxDays)
            throw new InvalidOperationException("schedule.occupancy_days_invalid");

        var zone = TimeZoneInfo.FindSystemTimeZoneById(query.TimeZoneId);

        _ = await _halls.FindAsync(query.HallId, query.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        var days = Enumerable.Range(0, query.Days).Select(i => query.FromDate.AddDays(i)).ToList();
        var rangeStart = LocalMidnightUtc(days[0], zone);
        var rangeEnd = LocalMidnightUtc(days[^1].AddDays(1), zone);

        // Two reads for the whole range, bucketed in memory: a week of five halls is ten reads, not 840.
        var slots = await _slots
            .GetOverlappingAsync(query.TenantId, rangeStart, rangeEnd, query.HallId, instructorId: null, excludeSlotId: null, cancellationToken)
            .ConfigureAwait(false);
        var grants = await _grants
            .ListForHallAsync(query.TenantId, query.HallId, rangeStart, rangeEnd, cancellationToken)
            .ConfigureAwait(false);

        // A class owned by the studio is its own schedule; one owned by a person is the renter's, in a hall they have the use of. Of the grants only
        // a rental window takes its hours (#7918): a standing grant is leave to create classes, and the classes it leads to are the slots above.
        var own = slots.Where(s => s.Owner.Kind == SlotOwnerKind.Studio).Select(Range).ToList();
        var rented = slots.Where(s => s.Owner.Kind != SlotOwnerKind.Studio).Select(Range)
            .Concat(grants.Where(g => g.ForRentalWindow).Select(g => (g.EffectiveFromUtc, g.EffectiveToUtc))).ToList();

        return [.. days.Select(day => DayOf(day, zone, query, own, rented))];
    }

    private static HallDayOccupancy DayOf(
        DateOnly day, TimeZoneInfo zone, GetHallOccupancyQuery query,
        List<(DateTimeOffset Start, DateTimeOffset End)> own, List<(DateTimeOffset Start, DateTimeOffset End)> rented)
    {
        var dayStart = LocalMidnightUtc(day, zone);
        var dayEnd = LocalMidnightUtc(day.AddDays(1), zone);

        var hours = new List<HallHour>();
        for (var start = dayStart; start < dayEnd; start = start.AddHours(1))
        {
            var end = start.AddHours(1);
            hours.Add(new HallHour(start, KindOf(start, end, zone, query, own, rented)));
        }

        return new HallDayOccupancy(day, hours, hours.Count(h => h.Kind == HallHourKind.Free));
    }

    private static HallHourKind KindOf(
        DateTimeOffset start, DateTimeOffset end, TimeZoneInfo zone, GetHallOccupancyQuery query,
        List<(DateTimeOffset Start, DateTimeOffset End)> own, List<(DateTimeOffset Start, DateTimeOffset End)> rented)
    {
        if (own.Any(r => r.Start < end && start < r.End))
            return HallHourKind.OwnSchedule;
        if (rented.Any(r => r.Start < end && start < r.End))
            return HallHourKind.Rented;

        if (start < query.NowUtc)
            return HallHourKind.NotOffered;

        if (query.OfferedHours is { } offered)
        {
            var local = TimeZoneInfo.ConvertTime(start, zone);
            var minute = local.Hour * 60 + local.Minute;
            if (!offered.TryGetValue(local.DayOfWeek, out var span) || minute < span.FromMinutes || minute + 60 > span.ToMinutes)
                return HallHourKind.NotOffered;
        }

        return HallHourKind.Free;
    }

    private static (DateTimeOffset, DateTimeOffset) Range(ScheduleSlot slot) => (slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc);

    // Midnight of a local day as an instant; a zone with no midnight on that date (a DST gap at 00:00) starts at the first valid time.
    private static DateTimeOffset LocalMidnightUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (zone.IsInvalidTime(local))
            local = local.AddMinutes(30);

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
