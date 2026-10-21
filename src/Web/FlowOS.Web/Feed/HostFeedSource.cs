// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

// «Студія» — the studio's (tenant's) own upcoming booking-open slots.
internal sealed class HostFeedSource
{
    // #3586 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. This source loads on the same
    // circuit as the rest of /me/feed, so its handler's read would race the page's own queries on the one
    // Scoped DbContext — the shape that produced #3396. Unlike «Розклад» (#3574), this is a ring cell and
    // ring-cell loads are deliberately NOT wrapped in SafeLoadAsync, so the lost race surfaces as an error
    // instead of a quiet empty cell. Each load runs in its own child scope.
    private readonly IServiceScopeFactory _scopeFactory;

    public HostFeedSource(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to)
    {
        // ONE private scope for the whole load (unit-of-work granularity, ADR-0014).
        await using var scope = _scopeFactory.CreateAsyncScope();
        var feed = scope.ServiceProvider.GetRequiredService<GetHostFeedHandler>();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var halls = scope.ServiceProvider.GetRequiredService<IHallRepository>();
        // #5565 — resolves its own child scope per operation, so this does not put a
        // circuit-lifetime DbContext back in the load (ADR-0014).
        var personAvatar = scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>();
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>();

        // A paused class joins the host's open list only while the class row that can say «пауза» is on (#8134, Release.Feed.ClassRow); resolved here so the source's own
        // constructor stays as it is.
        var classRow = scope.ServiceProvider.GetService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>()
            ?.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.FeedClassRow) ?? false;

        var slots = await feed
            .HandleAsync(new GetHostFeedQuery(tenantId, from, to, IncludePaused: classRow), CancellationToken.None)
            .ConfigureAwait(false);
        return await FeedSlotMapper.MapAsync(slots, tenants, halls, personAvatar, CancellationToken.None, taxonomy: taxonomy).ConfigureAwait(false);
    }
}
