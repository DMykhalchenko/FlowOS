// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// #7573 (DEC-311 item 6, D36-K-P2) — what a catalog card reads about WHEN: the nearest bookable classes, whether one is online,
// whether there is a free place today, and, for a space let by the hour, the free windows. One read for a page of cards.
//
// A card shows what the page shows (D36-P1), so every field here is one a public page already carries. There is no field for who
// is booked: a class has a count of free places and nothing else about its roster (INV-PRIV-003, pinned by CatalogSchedulePrivacyTests).

/// <summary>The pure half of the read: ordering, the limit of two, the free-places arithmetic and the runs of free hours. Kept apart from the
/// scopes and repositories so a test can state it.</summary>
public static class CatalogScheduleComposer
{
    public const int NearestLimit = CatalogSubjectSchedule.NearestLimit;
    public const int WindowLimit = 2;

    public static int FreePlaces(int capacity, int confirmed) => Math.Max(0, capacity - confirmed);

    // A subject's classes by start, the nearest NearestLimit of them as cards. The flags look at ALL the classes it was given, not only the two shown:
    // «Онлайн» and «Є місця сьогодні» are filters, and a teacher whose third class is online is still an online teacher.
    public static CatalogSubjectSchedule ForSubject(IEnumerable<CatalogClass> classes, CatalogRental? rental, DateTimeOffset? weekEndUtc = null)
    {
        var ordered = classes.OrderBy(c => c.StartUtc).ThenBy(c => c.SlotId).ToList();
        return new CatalogSubjectSchedule(
            [.. ordered.Take(NearestLimit)],
            ordered.Any(c => c.IsOnline),
            ordered.Any(c => c.IsToday && c.FreePlaces > 0),
            rental)
        {
            ThisWeek = weekEndUtc is { } end ? ordered.Count(c => c.StartUtc < end) : 0,
        };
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
