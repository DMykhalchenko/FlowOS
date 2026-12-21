// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using FlowOS.Web.LearningPaths;

namespace FlowOS.Web.Scheduling;

// #8969 — the booking sheet of `/s/{Slug}/book/{SlotId}` stands over the space's own page (#8956). Every open of a booking read the space's whole
// home TWICE (the booking's own «від N ₴» line and the page beneath) and its pages and plans once more: ~40 queries more than the sheet needs, on the
// hottest path of the product, measured. The page beneath is dimmed backdrop and the price line wants the cheapest plan, so both take a read of a minute
// ago — the same bound the class catalogue keeps. Only what stands under a sheet asks; the space's own page and its meta tags always read fresh. The
// read is public, the same anonymous page, never per viewer: who follows the space is read separately, every time. A space that is not there
// (a 404, a suspended one) is never kept.
public sealed class StudioHomeBeneathCache(TimeProvider clock)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private const int MaxEntries = 256;

    private readonly ConcurrentDictionary<string, Entry<StudioPublicHome>> _homes = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Entry<Extras>> _extras = new(StringComparer.OrdinalIgnoreCase);

    public void PutHome(string slug, StudioPublicHome home) => Put(_homes, slug, home);

    public bool TryGetHome(string slug, out StudioPublicHome home) => TryGet(_homes, slug, out home);

    public void PutExtras(string slug, IReadOnlyList<ContentHub.StudioContentPageLink> pages, IReadOnlyList<PublicPlanView> learningPlans) =>
        Put(_extras, slug, new Extras(pages, learningPlans));

    public bool TryGetExtras(string slug, out IReadOnlyList<ContentHub.StudioContentPageLink> pages, out IReadOnlyList<PublicPlanView> learningPlans)
    {
        var found = TryGet(_extras, slug, out var extras);
        (pages, learningPlans) = found ? (extras.Pages, extras.LearningPlans) : ([], []);
        return found;
    }

    private void Put<T>(ConcurrentDictionary<string, Entry<T>> entries, string slug, T value)
    {
        var now = clock.GetUtcNow();
        if (entries.Count >= MaxEntries)
        {
            foreach (var stale in entries.Where(e => now - e.Value.At > Lifetime).Select(e => e.Key).ToList())
                entries.TryRemove(stale, out _);
            if (entries.Count >= MaxEntries)
                return;
        }

        entries[slug] = new Entry<T>(value, now);
    }

    private bool TryGet<T>(ConcurrentDictionary<string, Entry<T>> entries, string slug, out T value)
    {
        if (entries.TryGetValue(slug, out var entry) && clock.GetUtcNow() - entry.At <= Lifetime)
        {
            value = entry.Value;
            return true;
        }

        value = default!;
        return false;
    }

    private sealed record Extras(IReadOnlyList<ContentHub.StudioContentPageLink> Pages, IReadOnlyList<PublicPlanView> LearningPlans);

    private sealed record Entry<T>(T Value, DateTimeOffset At);
}
