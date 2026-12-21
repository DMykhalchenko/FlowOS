// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>D52-X85 (board CalendarMonthTwoDisciplines, #7669): the dots under a date of the phone month — one per role, except that the role of the day's first class of two disciplines
/// is drawn as two element-colour dots, one of each discipline.</summary>
internal static class CalendarDayDots
{
    public static IReadOnlyList<string> Of<TItem>(IReadOnlyList<TItem> ordered, Func<string, string?>? elementOf)
        where TItem : IEventFeedItem
    {
        var dots = ordered.Select(i => i.CalendarRole).OfType<CalendarEventRole>().Distinct().Order()
            .Select(role => (Role: (CalendarEventRole?)role, Class: $"fcal-dot--{role.ToString().ToLowerInvariant()}")).ToList();
        if (TwoElements(ordered, elementOf) is not var (role, first, second))
        {
            return [.. dots.Select(d => d.Class)];
        }

        var at = dots.FindIndex(d => d.Role == role);
        dots.RemoveAt(at);
        dots.InsertRange(at, [(role, $"flow-el-{first.ToLowerInvariant()}"), (role, $"flow-el-{second.ToLowerInvariant()}")]);
        return [.. dots.Select(d => d.Class)];
    }

    private static (CalendarEventRole Role, string First, string Second)? TwoElements<TItem>(IReadOnlyList<TItem> ordered, Func<string, string?>? elementOf)
        where TItem : IEventFeedItem
    {
        foreach (var item in ordered)
        {
            if (item is { CalendarRole: { } role, DisciplineKey: { } key, SecondDisciplineKey: { } other }
                && elementOf?.Invoke(key) is { } first && elementOf(other) is { } second)
            {
                return (role, first, second);
            }
        }

        return null;
    }
}
