// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components;

// Owner, 2026-10-21: a contextual dock holds at most DockContext.MaxKeys keys, and the limit is the code's — ShellDockState refuses a dock with more. A surface whose state has more actions than that does not
// squeeze them in and does not scroll the pill: it puts the surplus BEHIND ONE KEY, «Ще» (the board's «⋯», EventDesk), which opens a sheet that lists them (DockMoreSheet), so nothing is cut and nothing is
// hidden off the edge. This is the stopgap for the screens not yet redone by their boards: when a board fixes the three keys of a surface, that surface stops needing it.
//
// The keys that stay: the first (the exit — «Назад», never a dead end), then the one that matters most (a Primary key, else the first after the exit), then «Ще» holding the rest in their own order.
public static class DockKeyLimit
{
    public static IReadOnlyList<DockKey> Cap(IReadOnlyList<DockKey> keys, string moreLabel, Action<IReadOnlyList<DockKey>> openMore)
    {
        if (keys.Count <= DockContext.MaxKeys)
            return keys;

        var exit = keys[0];
        var rest = keys.Skip(1).ToList();
        var kept = rest.FirstOrDefault(k => k.Kind == DockKeyKind.Primary) ?? rest[0];
        var surplus = rest.Where(k => !ReferenceEquals(k, kept)).ToList();

        var more = new DockKey(moreLabel, "more", EventCallback.Factory.Create(typeof(DockKeyLimit), () => openMore(surplus)), Overflow: surplus);
        return [exit, kept, more];
    }
}
