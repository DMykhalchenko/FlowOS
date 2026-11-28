// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.LearningPaths;

/// <summary>How a row of «Мої плани» draws its progress: one segment per step or level with the done ones filled, or one solid bar for a goal in hours or a long plan.</summary>
public enum MyPlanBarKind
{
    Segments,
    Solid,
}

/// <summary>One plan of «Мої плани» (boards MyPlans, DeskMyPlans, D52-X44 #11633). The words are the component's: this holds the facts a row is drawn from.</summary>
public sealed record MyPlanRow(
    Guid EnrollmentId,
    string Title,
    string? Owner,
    string Form,
    string? LevelName,
    bool IsCompleted,
    MyPlanBarKind BarKind,
    int BarTotal,
    int BarDone,
    int HoursMinutes,
    int? HoursGoalMinutes);

public sealed record MyPlansView(IReadOnlyList<MyPlanRow> Active, IReadOnlyList<MyPlanRow> Completed);

public static class MyPlansRows
{
    // The menu's tile draws up to 12 steps as segments and a longer plan as one bar (author of the boards, 02.11); the page draws a row the same way.
    public const int MaxSegments = 12;

    private const string Active = "Active";
    private const string Completed = "Completed";

    /// <summary>The plans a person holds: the ones still going first — the one nearest to its end first, as the menu's tile orders them —, then the finished ones, the one finished last first. A plan the person left is not shown.</summary>
    public static MyPlansView Build(IEnumerable<StudentEnrollmentSummary> enrollments)
    {
        var rows = enrollments
            .Where(e => e.Status is Active or Completed)
            .Select(e => (Row: RowOf(e), e.CompletedAt))
            .ToList();

        return new MyPlansView(
            [.. rows.Where(r => !r.Row.IsCompleted).Select(r => r.Row).OrderByDescending(Fraction).ThenBy(r => r.Title, StringComparer.CurrentCulture)],
            [.. rows.Where(r => r.Row.IsCompleted).OrderByDescending(r => r.CompletedAt).ThenBy(r => r.Row.Title, StringComparer.CurrentCulture).Select(r => r.Row)]);
    }

    private static MyPlanRow RowOf(StudentEnrollmentSummary e)
    {
        var completed = e.Status == Completed;
        var (kind, total, done) = e.Form switch
        {
            nameof(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Levels) when e.LevelCount > 0 =>
                (MyPlanBarKind.Segments, e.LevelCount, completed ? e.LevelCount : (e.LevelIndex ?? 0) + 1),
            nameof(FlowOS.Modules.LearningPaths.Domain.ValueObjects.PathForm.Hours) =>
                (MyPlanBarKind.Solid, e.HoursGoalMinutes ?? 0, completed ? e.HoursGoalMinutes ?? 0 : Math.Min(e.HoursMinutes, e.HoursGoalMinutes ?? 0)),
            _ => (e.RequiredTotal > MaxSegments ? MyPlanBarKind.Solid : MyPlanBarKind.Segments, e.RequiredTotal, completed ? e.RequiredTotal : e.RequiredComplete),
        };

        return new MyPlanRow(e.EnrollmentId, e.LearningPathTitle, e.OwnerName, e.Form, e.LevelName, completed, kind, total, done, e.HoursMinutes, e.HoursGoalMinutes);
    }

    private static double Fraction(MyPlanRow row) => row.BarTotal > 0 ? (double)row.BarDone / row.BarTotal : 0;
}
