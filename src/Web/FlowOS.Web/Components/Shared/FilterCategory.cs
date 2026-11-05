// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// What a FlowFilter category lets a person choose (components/FlowFilter/spec.md → Categories). The kind
// decides the card, not the surface: a surface hands FlowFilter its categories and reads the choice back.
public enum FilterCategoryKind
{
    Search,
    Single,
    Multi,
}

public sealed record FilterOption(string Key, string Label);

// Selected holds option keys; for Search it holds the one typed text. Empty = the default view, which is
// never a narrowing and never counts in the badge (D13-F4, D13-F5).
public sealed record FilterCategory(
    string Id,
    string Label,
    string Icon,
    FilterCategoryKind Kind,
    IReadOnlyList<FilterOption> Options,
    IReadOnlyList<string> Selected,
    // A SINGLE category that always has a value («Період · Усе», «Вид · Відкриті», the boards' fan): the option that is the default. Empty Selected = this one; picking it
    // goes back to Selected = [] — the default is never a narrowing and never counts (D13-F4/F5). Null for a category that has no default option (a search, a multi).
    string? DefaultKey = null,
    // The one line under the options («Період запамʼятовується для цієї стрічки на цьому пристрої.», board FeedCard); null = none.
    string? Help = null,
    // Why this category cannot be changed right now, in words («пошук читає все», board FeedFanSearching). Set = the category is drawn muted and is not an action; null = ordinary.
    string? Unavailable = null,
    // A MULTI whose options are ALL on at rest («Джерело · Мої події · Обрані викладачі · Обрані простори», boards RoleFilter / RoleFilterFollow, #9446): empty Selected = every
    // option on and never a narrowing; Selected holds the narrowed subset, and the card draws «Усі» to bring them all back.
    bool AllOnByDefault = false)
{
    public bool IsNarrowed => Selected.Count > 0 && Unavailable is null;

    // The default option's label, for a category that always shows its value even at rest.
    public string? DefaultLabel => DefaultKey is null ? null : Options.FirstOrDefault(o => o.Key == DefaultKey)?.Label;

    // Whether this option reads as chosen: a picked key, or — for a category with a default — the default while nothing else is picked.
    public bool IsOn(string key) => Selected.Contains(key) || (Selected.Count == 0 && (DefaultKey == key || AllOnByDefault));

    // The value as the fan plate and the summary line write it: «text» for a search, labels joined by «, ».
    public string ValueText => Kind == FilterCategoryKind.Search
        ? $"«{Selected[0]}»"
        : string.Join(", ", Selected.Select(key => Options.FirstOrDefault(o => o.Key == key)?.Label ?? key));
}

public static class FilterCategories
{
    // What the fan writes after a category's name: its value when narrowed, and for a category that always has one (a single with a default — «Період · Усе») its default too.
    public static string PlaqueValue(FilterCategory c) =>
        c.Unavailable is not null ? c.Unavailable
        : !c.IsNarrowed ? c.DefaultLabel ?? string.Empty
        : c.Kind == FilterCategoryKind.Multi && c.Selected.Count > 1 ? c.Selected.Count.ToString() : c.ValueText;

    // «Період · Тиждень» — the name with its value, as the fan plate and the dock's facet plaque write it (boards FeedFan, DockActionsFilter).
    public static string PlaqueText(FilterCategory c) => PlaqueValue(c) is { Length: > 0 } value ? $"{c.Label} · {value}" : c.Label;

    // The keys a tap on option `key` leaves chosen (empty = back to the default view). One rule for the phone card, the 768+ popover and the dock's facet column.
    public static IReadOnlyList<string> Pick(FilterCategory card, string key)
    {
        if (card.Kind != FilterCategoryKind.Multi)
            return card.Selected.Contains(key) || card.DefaultKey == key ? [] : [key];

        // A multi with a default («Статус · Майбутні») starts from that default, so adding «Завершені» keeps «Майбутні»; ending on the default alone, or on nothing, is "not narrowed".
        IReadOnlyList<string> current = card.Selected.Count == 0
            ? card.AllOnByDefault ? [.. card.Options.Select(o => o.Key)] : card.DefaultKey is { } defaultKey ? [defaultKey] : card.Selected
            : card.Selected;
        var next = current.Contains(key) ? current.Where(k => k != key).ToList() : [.. current, key];
        // An all-on category ends on every option, or on none, as «not narrowed»: nothing on would be a view with nothing in it.
        return next.Count == 0 || (card.DefaultKey is not null && next.Count == 1 && next[0] == card.DefaultKey) || (card.AllOnByDefault && next.Count == card.Options.Count) ? [] : next;
    }

    // The next category a key can land on from index `at`, walking in `step` direction past any that cannot be changed right now (a disabled key takes no focus, so the arrows must not stop on it);
    // null when there is none before the end of the fan.
    public static int? Step(IReadOnlyList<FilterCategory> categories, int at, int step)
    {
        for (var i = at + step; i >= 0 && i < categories.Count; i += step)
            if (categories[i].Unavailable is null)
                return i;
        return null;
    }
}

public sealed record FilterChange(string CategoryId, IReadOnlyList<string> Values);
