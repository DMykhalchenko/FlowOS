// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Caching.Hybrid;

namespace FlowOS.Web;

/// <summary>
/// #11840 — the entry of a platform-wide public read: kept in this process only, and read once however many requests find it expired.
/// The cached type carries <c>[ImmutableObject(true)]</c>, or every read pays a serialization round trip.
/// </summary>
internal static class PublicReadCache
{
    public static HybridCacheEntryOptions For(TimeSpan lifetime) => new()
    {
        Expiration = lifetime,
        LocalCacheExpiration = lifetime,
        Flags = HybridCacheEntryFlags.DisableDistributedCache,
    };
}
