// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Overview;

// A period as the owner draws it: the local calendar days [FirstDay, LastDay] and the instants they start and end at ([FromUtc, ToUtc)). Days in the owner's zone, instants in UTC.
public sealed record OverviewRange(DateOnly FirstDay, DateOnly LastDay, DateTimeOffset FromUtc, DateTimeOffset ToUtc);

// A count with the same count of the previous period. Previous is null when it could not be read; a zero is a zero.
public sealed record OverviewCount(int Value, int? Previous);

// The fill is a share (0..1) of the places of the closed classes; Previous likewise.
public sealed record OverviewRatio(double Value, double? Previous);

// D25-O4: «надійшло» of a space is the students' money and the rent, shown apart and added once. A half that could not be read is null and the total is then null too:
// a sum with a missing half is not the income of the space, it is a smaller number that looks like one.
public sealed record OverviewIncome(long? StudentsKopecks, long? RentKopecks, long? PreviousTotalKopecks)
{
    public long? TotalKopecks => StudentsKopecks is { } students && RentKopecks is { } rent ? students + rent : null;
}

// D25-O3: students who joined the space in the period, and how many of them came a second time. Previous is the number who joined in the period before.
public sealed record OverviewNewStudents(int New, int Returned, int? PreviousNew);

// D25-O5: one bar of «Відвідування по тижнях». A week runs Monday to Sunday in the owner's zone; the one that contains now is unfinished and drawn lighter.
public sealed record OverviewWeek(DateOnly FirstDay, DateOnly LastDay, int Attendance, bool IsUnfinished);

// D25-O6: one row of «Заповненість занять» — the classes of one title at one time of day, over the days of the week they run on. Fill is 0..1.
public sealed record OverviewClassFill(string Title, IReadOnlyList<DayOfWeek> Days, TimeOnly StartTime, int Classes, double Fill);

// The read model of the overview of a space (DEC-268). A section that could not be read is null — «невідомо», never a zero nobody measured — and only that section: the rest of the page still answers.
public sealed record SpaceOverview(
    OverviewPeriod Period,
    OverviewRange Current,
    OverviewRange Previous,
    // D25-O3, «присутні, без скасованих»: Students marked Present at the classes of the period that were closed.
    OverviewCount? Attendance,
    OverviewRatio? Fill,
    OverviewIncome? Income,
    OverviewNewStudents? NewStudents,
    IReadOnlyList<OverviewWeek>? Weeks,
    // Fullest first.
    IReadOnlyList<OverviewClassFill>? Classes,
    // DEC-286 (D29-E4): the numbers exist after the first closed class; before it the page shows its empty state.
    bool? HasClosedClass);
