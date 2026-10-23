// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// #7573 (DEC-311 item 6, D36-K-P2) — what a catalog card reads about WHEN: the nearest bookable classes, whether one is online,
// whether there is a free place today, and, for a space let by the hour, the free windows. One read for a page of cards.
//
// A card shows what the page shows (D36-P1), so every field here is one a public page already carries. There is no field for who
// is booked: a class has a count of free places and nothing else about its roster (INV-PRIV-003, pinned by CatalogSchedulePrivacyTests).

/// <summary>The actors (teachers) and spaces (tenants) of one catalog page. <see cref="NowUtc"/> is a parameter so the answer is reproducible.</summary>
public sealed record CatalogScheduleRequest(
    IReadOnlyCollection<Guid> ActorIds,
    IReadOnlyCollection<Guid> TenantIds,
    DateTimeOffset NowUtc);

/// <summary>One bookable class in the shape of a row of <c>/p</c> or <c>/s</c>. <see cref="FreePlaces"/> is capacity less confirmed bookings, never below 0;
/// 0 means the row offers the waitlist («У чергу»).</summary>
public sealed record CatalogClass(
    Guid SlotId,
    string? TenantSlug,
    string? StudioName,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string? InstructorName,
    int Capacity,
    int FreePlaces,
    long? PriceKopecks,
    bool IsOnline,
    bool IsToday)
{
    // The same door the rows of /p and /s use: a studio-less class books through the slug-less route.
    public string BookingHref => TenantSlug is null ? $"/events/{SlotId}/book" : $"/s/{TenantSlug}/book/{SlotId}";
}

/// <summary>A run of free hours of one hall today, as the hall's studio offers them for rent. The tariff is the studio's published one
/// («денний тариф» / evening from <see cref="IsEvening"/>); who holds the other hours, and why, never travels.</summary>
public sealed record CatalogFreeWindow(
    Guid HallId,
    string HallName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    long HourPriceKopecks,
    bool IsEvening);

/// <summary>The hourly-rental accent of a space (D19-S7): how many halls it lets and for how many people, from what hour price, and what is free today.</summary>
public sealed record CatalogRental(
    int HallCount,
    int MaxPeople,
    long FromHourPriceKopecks,
    int FreeHoursToday,
    IReadOnlyList<CatalogFreeWindow> Windows);

public sealed record CatalogSubjectSchedule(
    IReadOnlyList<CatalogClass> Nearest,
    bool HasOnline,
    bool HasPlacesToday,
    CatalogRental? Rental)
{
    public static CatalogSubjectSchedule Empty { get; } = new([], false, false, null);
}

/// <summary>Keyed by the id the caller asked with; a subject with nothing to show is present with <see cref="CatalogSubjectSchedule.Empty"/>.</summary>
public sealed record CatalogSchedule(
    IReadOnlyDictionary<Guid, CatalogSubjectSchedule> ByActor,
    IReadOnlyDictionary<Guid, CatalogSubjectSchedule> ByTenant);

/// <summary>The pure half of the read: ordering, the limit of two, the free-places arithmetic and the runs of free hours. Kept apart from the
/// scopes and repositories so a test can state it.</summary>
public static class CatalogScheduleComposer
{
    public const int NearestLimit = 2;
    public const int WindowLimit = 2;

    public static int FreePlaces(int capacity, int confirmed) => Math.Max(0, capacity - confirmed);

    // A subject's classes by start, the nearest NearestLimit of them as cards. The flags look at ALL the classes it was given, not only the two shown:
    // «Онлайн» and «Є місця сьогодні» are filters, and a teacher whose third class is online is still an online teacher.
    public static CatalogSubjectSchedule ForSubject(IEnumerable<CatalogClass> classes, CatalogRental? rental)
    {
        var ordered = classes.OrderBy(c => c.StartUtc).ThenBy(c => c.SlotId).ToList();
        return new CatalogSubjectSchedule(
            [.. ordered.Take(NearestLimit)],
            ordered.Any(c => c.IsOnline),
            ordered.Any(c => c.IsToday && c.FreePlaces > 0),
            rental);
    }

    // Consecutive Free hours of one day become one window. Any other kind — busy for whatever reason, not offered, already begun — ends the run, and the reason is not kept.
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> FreeRuns(IReadOnlyList<HallHour> hours)
    {
        var runs = new List<(DateTimeOffset, DateTimeOffset)>();
        DateTimeOffset? start = null;
        DateTimeOffset end = default;
        foreach (var hour in hours)
        {
            if (hour.Kind == HallHourKind.Free)
            {
                start ??= hour.StartUtc;
                end = hour.StartUtc.AddHours(1);
                continue;
            }

            if (start is { } s)
                runs.Add((s, end));
            start = null;
        }

        if (start is { } last)
            runs.Add((last, end));
        return runs;
    }
}
