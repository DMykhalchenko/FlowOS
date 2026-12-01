// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.People;

// #11449 — the one order of a list of people, by the name the person reads on the row: named rows first, case-insensitive, and a
// stable key last, so two people with one name keep one order between reads. A row with no resolvable name (an unresolved walk-in, a
// rented-hall booking, an erased client) goes last and is not hidden. The comparer is the culture's; the Ukrainian collation question
// is answered here, once, by the layer that settles it (docs/ui/redesign/list-order-audit.md, L1).
public static class PersonNameOrder
{
    public static IOrderedEnumerable<T> ByName<T>(this IEnumerable<T> rows, Func<T, string?> name, params Func<T, Guid>[] tieBreaks)
    {
        var ordered = rows
            .OrderBy(r => string.IsNullOrWhiteSpace(name(r)))
            .ThenBy(r => name(r)?.Trim() ?? string.Empty, StringComparer.CurrentCultureIgnoreCase);
        foreach (var tieBreak in tieBreaks)
            ordered = ordered.ThenBy(tieBreak);
        return ordered;
    }
}
