// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// What the platform knows of one teacher for the activation cohorts (#11814, flowos-marketing#40). It carries no name and no
/// id: the caller joins the three modules' reads by actor and hands over only these times, so nothing built from it can name a
/// person. <see cref="SignedUpAtUtc"/> is when the profile was created; <see cref="PageReady"/> is the profile being linkable
/// now (active, with a real slug), P1; <see cref="ClassesCreatedAtUtc"/> are the instants the teacher's own classes were
/// created; <see cref="ClassesHeldAtUtc"/> the instants classes of theirs were held.
/// </summary>
public readonly record struct TeacherActivationFacts(
    DateTimeOffset SignedUpAtUtc,
    bool PageReady,
    IReadOnlyList<DateTimeOffset> ClassesCreatedAtUtc,
    IReadOnlyList<DateTimeOffset> ClassesHeldAtUtc);

/// <summary>
/// One row of the table «Активація викладачів». The step counts are null where the cohort is not old enough to know them, which
/// is not a zero (a count of 0 is a claim the page must not make for a week whose period has not passed).
/// </summary>
public sealed record TeacherActivationRow(
    DateOnly WeekStart,
    bool IsOtherWeeks,
    int Registered,
    int PageReached,
    int? ClassWithinSevenDays,
    int? SecondClassWithinFourteenDays,
    int? ClassHeldInDays22To30);

/// <summary>
/// Early signs of a teacher's retention, per week of sign-up (the markers asked for in flowos-marketing#40): P1 the page is
/// ready, P2 a first class created within <see cref="FirstClassDays"/> days of the sign-up, P3 a second class created within
/// <see cref="SecondClassDays"/> days of the first, P4 a class held on days <see cref="HeldFromDay"/>–<see cref="HeldToDay"/> after the sign-up.
/// The sign-up stands for the moment P1 was reached: the profile keeps no time for becoming linkable.
/// </summary>
/// <remarks>
/// A step is known for a week only once its period has passed for the last person who signed up that week, so a week is never
/// shown with a count that can still grow: P2 after 7 days, P3 after 7 + 14, P4 after the last of its days (31 days). A week of
/// fewer than <see cref="MinWeek"/> teachers gets no row of its own; those weeks are folded into one «other weeks» row, shown only
/// when it holds <see cref="MinWeek"/> or more, and a step on it is known only when it is known for every week folded into it.
/// The current week, still running, is not a row. Sums only, no person is in the answer.
/// </remarks>
public static class TeacherActivationCohorts
{
    public const int WeekCount = 6;

    public const int MinWeek = 3;

    public const int FirstClassDays = 7;

    public const int SecondClassDays = 14;

    public const int HeldFromDay = 22;

    public const int HeldToDay = 30;

    /// <summary>The first Monday (UTC) of the window: the six full weeks before the week that contains <paramref name="now"/>.</summary>
    public static DateOnly FirstWeekAt(DateTimeOffset now) => MondayOf(now).AddDays(-7 * WeekCount);

    public static IReadOnlyList<TeacherActivationRow> Fold(IEnumerable<TeacherActivationFacts> teachers, DateTimeOffset now)
    {
        var firstWeek = FirstWeekAt(now);
        var weeks = Enumerable.Range(0, WeekCount).Select(i => firstWeek.AddDays(7 * i)).ToList();
        var byWeek = weeks.ToDictionary(w => w, _ => new List<TeacherActivationFacts>());

        foreach (var teacher in teachers)
        {
            var week = MondayOf(teacher.SignedUpAtUtc);
            if (byWeek.TryGetValue(week, out var group))
                group.Add(teacher);
        }

        var rows = new List<TeacherActivationRow>();
        var smallWeeks = new List<(DateOnly Week, List<TeacherActivationFacts> Group)>();
        foreach (var week in weeks)
        {
            var group = byWeek[week];
            if (group.Count == 0)
                continue;

            if (group.Count < MinWeek)
                smallWeeks.Add((week, group));
            else
                rows.Add(RowOf(week, false, group, now, [week]));
        }

        var folded = smallWeeks.SelectMany(s => s.Group).ToList();
        if (folded.Count >= MinWeek)
            rows.Add(RowOf(firstWeek, true, folded, now, [.. smallWeeks.Select(s => s.Week)]));

        return rows;
    }

    private static TeacherActivationRow RowOf(
        DateOnly weekStart, bool other, List<TeacherActivationFacts> group, DateTimeOffset now, IReadOnlyList<DateOnly> weeks)
    {
        var lastWeek = weeks.Max();
        var weekEnd = new DateTimeOffset(lastWeek.AddDays(7).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        int? KnownCount(int daysAfterWeekEnd, Func<TeacherActivationFacts, bool> reached) =>
            now >= weekEnd.AddDays(daysAfterWeekEnd) ? group.Count(reached) : null;

        return new TeacherActivationRow(
            weekStart,
            other,
            group.Count,
            group.Count(t => t.PageReady),
            KnownCount(FirstClassDays, ReachedClass),
            KnownCount(FirstClassDays + SecondClassDays, ReachedSecondClass),
            KnownCount(HeldToDay + 1, ReachedHeld));
    }

    private static bool ReachedClass(TeacherActivationFacts t) =>
        t.PageReady && t.ClassesCreatedAtUtc.Any(c => c <= t.SignedUpAtUtc.AddDays(FirstClassDays));

    private static bool ReachedSecondClass(TeacherActivationFacts t)
    {
        if (!ReachedClass(t))
            return false;

        var created = t.ClassesCreatedAtUtc.Order().ToList();
        return created.Count >= 2 && created[1] <= created[0].AddDays(SecondClassDays);
    }

    private static bool ReachedHeld(TeacherActivationFacts t) =>
        t.PageReady
        && t.ClassesHeldAtUtc.Any(h => h >= t.SignedUpAtUtc.AddDays(HeldFromDay) && h < t.SignedUpAtUtc.AddDays(HeldToDay + 1));

    private static DateOnly MondayOf(DateTimeOffset instant)
    {
        var day = DateOnly.FromDateTime(instant.UtcDateTime);
        return day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
    }
}
