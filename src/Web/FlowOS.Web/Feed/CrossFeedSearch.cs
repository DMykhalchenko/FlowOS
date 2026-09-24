// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// One cell's share of a header-search result: how many of its rows match, and the first few to show.
public sealed record CrossFeedHit(
    string GroupId,
    string LabelKey,
    string? SectionId,
    int Count,
    IReadOnlyList<IEventFeedItem> Top);

// The header search (#6172). Two questions, deliberately priced differently:
//  - which CELLS does this actor reach — answered from the ring's descriptors, so suggestions can follow
//    every keystroke without loading anything;
//  - which ROWS match — a fan-out over every cell's own loader, over the cell's own window
//    (FeedWindowPolicy), asked only when the visitor confirms. No new read path: each loader is the one
//    the cell already runs for this actor, so nothing becomes visible that the ring did not already show.
//
// Both run in a CHILD scope. The search lives in MainLayout, beside whatever page is open, and in Blazor
// Server one DI scope is the circuit — so loading nineteen cells on the circuit's scoped DbContexts while
// the feed page loads its own would race on them (#2453, ADR-0014). A child scope owns its contexts.
public sealed class CrossFeedSearch(IServiceScopeFactory scopes, ILogger<CrossFeedSearch> logger)
{
    public const int TopPerCell = 3;

    public async Task<IReadOnlyList<FeedGroup>> GetCellsAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();
        return await store.GetGroupsAsync(actorId, tenantId, roles);
    }

    public async Task<IReadOnlyList<CrossFeedHit>> SearchAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles, string query,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
            return [];

        var q = query.Trim();
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();
        var groups = await store.GetGroupsAsync(actorId, tenantId, roles);
        var now = DateTimeOffset.UtcNow;
        var hits = new List<CrossFeedHit>();

        // Sequential on purpose: the cells share this scope's contexts, so running them in parallel would
        // recreate, inside the child scope, the very race the child scope exists to avoid.
        foreach (var group in groups)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (from, to) = FeedWindowPolicy.For(group, now);
            IReadOnlyList<IEventFeedItem> rows;
            try
            {
                rows = await group.Loader(from, to);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One cell that cannot load must not blank the answer for the other eighteen; the cell
                // itself still shows its own error state when opened.
                logger.LogWarning(ex, "Header search skipped feed cell {GroupId}", group.Id);
                continue;
            }

            var matches = rows
                .Where(i => FeedFilter.MatchesText(i, q))
                .OrderByDescending(i => i.FeedTime)
                .ToList();
            if (matches.Count > 0)
                hits.Add(new CrossFeedHit(group.Id, group.LabelKey, group.SectionId, matches.Count, [.. matches.Take(TopPerCell)]));
        }

        return hits;
    }
}
