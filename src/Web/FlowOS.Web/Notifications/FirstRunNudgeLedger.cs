// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;
using Microsoft.Extensions.Caching.Memory;

namespace FlowOS.Web.Notifications;

// Remembers, for this process, that a person's first-run nudges for a facet are settled (each one created, or already there), so
// MainLayout does not repeat the whole request on every page load. Without it every layout render — twice per full page load, once for
// the HTML and once when the circuit starts — ran the handler's preference, quiet-hours and duplicate reads and a final insert that the
// database refuses, only to learn the nudges exist (~20 commands and a thrown DuplicateRequest per pass, measured on /calendar #9384).
//
// A boolean per (person, facet) and nothing else: it holds no tenant data and cannot hand one person's state to another, and a lost entry
// (restart, eviction, expiry) only means one more idempotent attempt. Its own bounded cache for the reason GeoSuggestionCache gives (#3537).
public sealed class FirstRunNudgeLedger : IDisposable
{
    private const int MaxEntries = 50_000;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(6);

    public static FirstRunNudgeLedger Shared { get; } = new();

    private readonly MemoryCache _settled = new(new MemoryCacheOptions { SizeLimit = MaxEntries });

    public bool IsSettled(Guid actorId, AppFacet facet) => _settled.TryGetValue(Key(actorId, facet), out _);

    public void Settle(Guid actorId, AppFacet facet) =>
        _settled.Set(Key(actorId, facet), true, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = Lifetime });

    public void Dispose() => _settled.Dispose();

    private static string Key(Guid actorId, AppFacet facet) => $"{actorId:N}:{facet}";
}
