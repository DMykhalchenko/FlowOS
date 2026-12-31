// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// D52-H2: a row does not grow with its data. A person's disciplines (or any long collection) are one line — the first few, then «+N»
// («Hatha, Iyengar · +12»); the whole list is in the person's card.
public static class ListCaption
{
    public const int DefaultShown = 2;

    public static string Capped(IReadOnlyList<string> items, int shown = DefaultShown, string separator = ", ")
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfLessThan(shown, 1);

        var head = string.Join(separator, items.Take(shown));
        var more = items.Count - shown;
        return more > 0 ? $"{head} · +{more}" : head;
    }
}
