// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>
/// Which pages were indexable the last time they were resolved, so a page that was keeps that state down to half the line (§4.3) instead of flipping in and
/// out of the sitemap on a quiet week. In memory on purpose: it is a hysteresis, not a record. A restart forgets it, and the cost is bounded — a page between
/// half the line and the line is Thin until it climbs back, which is the state it would have had before it ever reached the line.
/// </summary>
public interface IClassCatalogueIndexMemory
{
    bool WasIndexable(string path);

    void Remember(string path, bool indexable);
}

public sealed class ClassCatalogueIndexMemory : IClassCatalogueIndexMemory
{
    private readonly ConcurrentDictionary<string, bool> _indexable = new(StringComparer.Ordinal);

    public bool WasIndexable(string path) => _indexable.TryGetValue(path, out var was) && was;

    public void Remember(string path, bool indexable) => _indexable[path] = indexable;
}
