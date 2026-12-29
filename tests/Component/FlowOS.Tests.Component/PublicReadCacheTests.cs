// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Web;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.SEO;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

/// <summary>#11840 — the platform-wide public reads go through HybridCache: one read for every request that finds the entry missing.</summary>
public sealed class PublicReadCacheTests
{
    [Fact]
    public async Task RequestsThatArriveTogether_ShareOneRead()
    {
        await using var provider = PublicReadCacheHost.Create();
        var cache = provider.GetRequiredService<HybridCache>();
        var reads = 0;
        var release = new TaskCompletionSource();

        var waiting = Enumerable.Range(0, 20).Select(_ => cache.GetOrCreateAsync("public", async _ =>
        {
            Interlocked.Increment(ref reads);
            await release.Task;
            return 1;
        }, PublicReadCache.For(TimeSpan.FromSeconds(60))).AsTask()).ToList();
        release.SetResult();
        await Task.WhenAll(waiting);

        Assert.Equal(1, reads);
    }

    // Without [ImmutableObject(true)] the cache serializes a copy per read, and a set or an interface in these types would have to survive it.
    [Fact]
    public async Task TheCachedReads_AreHandedOutAsTheSameInstance()
    {
        await using var provider = PublicReadCacheHost.Create();
        var cache = provider.GetRequiredService<HybridCache>();
        var placement = new ClassCataloguePlacement(new ClassCatalogueSupply(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], 0, 0, new Dictionary<string, int>(), []), []);
        var activity = PublicClassActivityReader.From([]);
        await cache.SetAsync("placement", placement);
        await cache.SetAsync("activity", activity);

        Assert.Same(placement, await cache.GetOrCreateAsync<ClassCataloguePlacement>("placement", _ => throw new InvalidOperationException()));
        Assert.Same(activity, await cache.GetOrCreateAsync<PublicClassActivity>("activity", _ => throw new InvalidOperationException()));
    }
}
