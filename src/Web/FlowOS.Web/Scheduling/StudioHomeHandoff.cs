// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;

namespace FlowOS.Web.Scheduling;

// #12499 — the studio's public home is prerendered, and when the circuit then takes the page over it runs OnParametersSetAsync again from nothing: `_loading` is true, so the first
// interactive render swaps a screenful of prerendered content for a one-line «Завантаження…» and back once the read returns — on a cold slow-4G phone two layout shifts of 0.75
// (CLS 1.5, measured on prod 09.12 under Lighthouse's throttle). The prerender hands what it read to its own circuit here, so the first interactive render is the page that is already
// on screen. The read is public (the same anonymous page), taken once, and kept for a couple of minutes only: a circuit that does not start in that time simply reads again.
public sealed class StudioHomeHandoff(TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private const int MaxEntries = 256;

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public void Put(string slug, StudioPublicHome? home, PublicSpaceStatus? off, IReadOnlyList<ContentHub.StudioContentPageLink> pages, IReadOnlyList<LearningPaths.PublicPlanView> plans)
    {
        var now = clock.GetUtcNow();
        if (_entries.Count >= MaxEntries)
        {
            foreach (var stale in _entries.Where(e => now - e.Value.At > Lifetime).Select(e => e.Key).ToList())
                _entries.TryRemove(stale, out _);
            if (_entries.Count >= MaxEntries)
                return;
        }

        _entries[slug] = new Entry(home, off, pages, plans, now);
    }

    public bool TryTake(string slug, out StudioPublicHome? home, out PublicSpaceStatus? off, out IReadOnlyList<ContentHub.StudioContentPageLink> pages, out IReadOnlyList<LearningPaths.PublicPlanView> plans)
    {
        if (_entries.TryRemove(slug, out var entry) && clock.GetUtcNow() - entry.At <= Lifetime)
        {
            (home, off, pages, plans) = (entry.Home, entry.Off, entry.Pages, entry.Plans);
            return true;
        }

        (home, off, pages, plans) = (null, null, [], []);
        return false;
    }

    private sealed record Entry(StudioPublicHome? Home, PublicSpaceStatus? Off, IReadOnlyList<ContentHub.StudioContentPageLink> Pages, IReadOnlyList<LearningPaths.PublicPlanView> Plans, DateTimeOffset At);
}
