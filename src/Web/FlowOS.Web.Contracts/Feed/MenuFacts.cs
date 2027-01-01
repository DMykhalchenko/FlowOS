// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.Feed;

// What the tiles of «Меню» variant D say about the person's own places (D52-N13, boards MenuPlaces*). Each fact is read by the reader that already owns it — never a second query of the same thing.
public sealed record MenuClassFact(string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string? Where = null, int? Booked = null, int? Capacity = null, Guid? SlotId = null);

// `EnrollmentId` is what a tap on the plan opens: THAT plan's card in the learner's cell «Навчання».
// #13924 — `Done` of `Total` is steps, or levels passed (the one at `Done` is the person's), or minutes of the goal, by `Form`.
public sealed record MenuPlanFact(string Title, string? Owner, int Done, int Total, Guid EnrollmentId = default, string Form = nameof(PathForm.Steps), string? LevelName = null);

// `Now` is the class on right now, `Then` the one after it (today only); both absent when the studio has nothing more today.
public sealed record MenuSpaceToday(MenuClassFact? Now, MenuClassFact? Then);

public sealed record MenuFacts(
    MenuSpaceToday? SpaceToday,
    MenuClassFact? TeacherNext,
    IReadOnlyList<MenuPlanFact> Plans,
    int RentDue,
    bool LetsHalls,
    bool Rents = false,
    // The rental requests that wait for THIS space's answer (pending, still confirmable) — the one action count of «Запити на оренду»; a read or decided request is not counted, nor is a notification (D52-N7).
    int RentalRequests = 0)
{
    public static readonly MenuFacts Empty = new(null, null, [], 0, false);
}

public static class MenuFactsRules
{
    // The class on right now and the one after it, out of a day's classes in any order. A class that has ended is neither.
    public static MenuSpaceToday SpaceToday(IEnumerable<MenuClassFact> classes, DateTimeOffset now)
    {
        var upcoming = classes.Where(c => c.EndUtc > now).OrderBy(c => c.StartUtc).ToList();
        var live = upcoming.FirstOrDefault(c => c.StartUtc <= now);
        var then = upcoming.FirstOrDefault(c => c.StartUtc > now);
        return new MenuSpaceToday(live ?? then, live is null ? upcoming.Skip(1).FirstOrDefault() : then);
    }

    public static bool IsLive(MenuClassFact fact, DateTimeOffset now) => fact.StartUtc <= now && fact.EndUtc > now;

    // «Мої плани»: a plan is shown while it is not complete, the one nearest to the end first (the owner's board: «3 з 8», «5 з 6»).
    public static IReadOnlyList<MenuPlanFact> PlansOf(IEnumerable<StudentEnrollmentSummary> enrollments) =>
        ActivePlans(enrollments.Where(e => e.Status == "Active").Select(PlanFact));

    private static MenuPlanFact PlanFact(StudentEnrollmentSummary e)
    {
        var (done, total) = e.Form switch
        {
            nameof(PathForm.Levels) => (e.LevelIndex ?? 0, e.LevelCount),
            nameof(PathForm.Hours) => (Math.Min(e.HoursMinutes, e.HoursGoalMinutes ?? 0), e.HoursGoalMinutes ?? 0),
            _ => (e.RequiredComplete, e.RequiredTotal),
        };
        return new MenuPlanFact(e.LearningPathTitle, e.OwnerName, done, total, e.EnrollmentId, e.Form, e.LevelName);
    }

    public static IReadOnlyList<MenuPlanFact> ActivePlans(IEnumerable<MenuPlanFact> plans) =>
        [.. plans.Where(p => p.Total > 0 && p.Done < p.Total).OrderByDescending(p => (double)p.Done / p.Total).ThenBy(p => p.Title, StringComparer.CurrentCulture)];
}
