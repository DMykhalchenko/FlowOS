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
    IReadOnlyList<string> Selected)
{
    public bool IsNarrowed => Selected.Count > 0;

    // The value as the fan plate and the summary line write it: «text» for a search, labels joined by «, ».
    public string ValueText => Kind == FilterCategoryKind.Search
        ? $"«{Selected[0]}»"
        : string.Join(", ", Selected.Select(key => Options.FirstOrDefault(o => o.Key == key)?.Label ?? key));
}

public sealed record FilterChange(string CategoryId, IReadOnlyList<string> Values);
