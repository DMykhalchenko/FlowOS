// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace FlowOS.Web.Public;

// #13877 — a prerendered page keeps what it read for its own circuit, so the first interactive render is the page already on screen instead of a skeleton and a second
// read. The key travels in the page's persisted state: each prerender is paired with its own circuit, so what one viewer read is never handed to another. Taken once and
// kept for two minutes; a circuit that finds nothing reads again.
public sealed class PrerenderHandoff<T>(TimeProvider clock)
    where T : class
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private const int MaxEntries = 256;

    private readonly ConcurrentDictionary<string, (T Value, DateTimeOffset At)> _entries = new(StringComparer.Ordinal);

    // Null when full: the page then has no key and the circuit reads for itself.
    public string? Put(T value)
    {
        var now = clock.GetUtcNow();
        if (_entries.Count >= MaxEntries)
        {
            foreach (var stale in _entries.Where(e => now - e.Value.At > Lifetime).Select(e => e.Key).ToList())
                _entries.TryRemove(stale, out _);
            if (_entries.Count >= MaxEntries)
                return null;
        }

        var key = Guid.NewGuid().ToString("N");
        _entries[key] = (value, now);
        return key;
    }

    public bool TryTake(string key, [NotNullWhen(true)] out T? value)
    {
        value = _entries.TryRemove(key, out var entry) && clock.GetUtcNow() - entry.At <= Lifetime ? entry.Value : null;
        return value is not null;
    }
}
