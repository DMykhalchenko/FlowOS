// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications.ActionItems;

/// <summary>
/// #11449 (F4) — the order of «Потребує дії». The stored rows come from the query already in its order (deadline, then the class's start, nulls last, then creation; the spec
/// `NeedsActionBlock` says «no special case for any type»). The student's OWN unpaid bookings are not stored — they are a projection of the feed — so they are merged into that
/// order by the same two keys instead of being appended after it: a payment due tomorrow stands above a reminder due next week. A stored row stays first on a tie.
/// </summary>
public static class ActionRowOrder
{
    public static IReadOnlyList<ActionItemRow> Merge(IReadOnlyList<ActionItemRow> stored, IReadOnlyList<ActionItemRow> own)
    {
        if (own.Count == 0)
            return stored;

        var ownInOrder = own
            .OrderBy(r => r.Item.DeadlineUtc is null).ThenBy(r => r.Item.DeadlineUtc)
            .ThenBy(r => r.Item.ClassStartsAtUtc is null).ThenBy(r => r.Item.ClassStartsAtUtc)
            .ToList();

        var merged = new List<ActionItemRow>(stored.Count + ownInOrder.Count);
        var s = 0;
        var o = 0;
        while (s < stored.Count && o < ownInOrder.Count)
            merged.Add(StrictlyBefore(ownInOrder[o], stored[s]) ? ownInOrder[o++] : stored[s++]);

        merged.AddRange(stored.Skip(s));
        merged.AddRange(ownInOrder.Skip(o));
        return merged;
    }

    private static bool StrictlyBefore(ActionItemRow a, ActionItemRow b)
    {
        var byDeadline = Compare(a.Item.DeadlineUtc, b.Item.DeadlineUtc);
        return byDeadline != 0 ? byDeadline < 0 : Compare(a.Item.ClassStartsAtUtc, b.Item.ClassStartsAtUtc) < 0;
    }

    // Nulls last: an item with no date waits after every item that has one.
    private static int Compare(DateTimeOffset? x, DateTimeOffset? y) => (x, y) switch
    {
        (null, null) => 0,
        (null, _) => 1,
        (_, null) => -1,
        _ => x.Value.CompareTo(y!.Value),
    };
}
