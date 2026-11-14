// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Feed;

// «Простори» (#2322): unclaimed open slots — no instructor assigned yet — across every studio the
// practitioner actively collaborates with. Distinct from TeacherCommitmentFeedSource (own taught
// classes) and from #2329's whole-studio /practitioner/schedule (every instructor, not just unclaimed).
internal sealed class SpacesFeedSource
{
    private readonly ICollaborationClient _collaborations;
    private readonly IPractitionerScheduleClient _schedule;
    private readonly ILogger<SpacesFeedSource> _logger;

    public SpacesFeedSource(ICollaborationClient collaborations, IPractitionerScheduleClient schedule, ILogger<SpacesFeedSource> logger)
    {
        _collaborations = collaborations;
        _schedule = schedule;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to)
    {
        var active = (await _collaborations.GetOwnCollaborationsAsync(actorId, CancellationToken.None).ConfigureAwait(false))
            .Where(c => c.Status == "Active")
            .ToList();

        if (active.Count == 0)
            return [];

        var items = new List<IEventFeedItem>();
        // Guarded PER TENANT, not once for the whole source: unlike a single-query source, this one fans
        // out across every active collaboration — one studio's query failing (a transient error, a studio
        // mid-migration) must not blank every OTHER studio's unclaimed slots too. Each tenant degrades to
        // empty independently and is logged; DefaultActiveFeedStore's SafeLoadAsync wraps the source as a
        // whole for the "one broken source doesn't take down the ring" case, this adds the finer-grained
        // "one broken studio doesn't take down the rest of this source" guarantee.
        foreach (var collaboration in active)
        {
            var tenantId = new TenantId(collaboration.TenantId);
            try
            {
                var slots = await _schedule.GetUnclaimedOpenSlotsAsync(tenantId, from, to, CancellationToken.None).ConfigureAwait(false);
                items.AddRange(slots.Select(s => (IEventFeedItem)new FeedEventItemDto(
                    s.Id,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    collaboration.TenantName ?? string.Empty,
                    InstructorDisplayName: string.Empty,
                    CapacityTotal: s.Capacity,
                    StudioTenantId: tenantId,
                    SpaceId: tenantId.Value)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Spaces feed source failed for tenant {TenantId}; degrading it to empty.", tenantId.Value);
            }
        }

        return items;
    }
}
