using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Заняття» (#2532, epic #2473) — every class of the studio, ANY status, replacing the retired
// /admin/schedule list. This is not a re-projection of an existing view: the studio's «Студія» cell shows
// only booking-open slots that have an instructor, so a DRAFT class is invisible in the feed entirely.
// Folding the admin list away without this cell would have left the studio blind to the classes it has not
// opened yet.
internal sealed class SlotsFeedSource
{
    private readonly IScheduleAdminClient _schedule;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public SlotsFeedSource(IScheduleAdminClient schedule, IStringLocalizer<PublicResource> localizer)
    {
        _schedule = schedule;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var slots = await _schedule
            .GetSlotsInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        return slots
            .Select(s => (IEventFeedItem)new SlotFeedItem(s, LocalizeStatus(s.Status)))
            .ToList();
    }

    // ScheduleSlotDto.Status is the raw enum name; it must not reach the UI unlocalized (the leak #2440
    // fixed for payment status).
    private string LocalizeStatus(string status)
    {
        var localized = _localizer[$"SlotStatus.{status}"];
        return localized.ResourceNotFound ? status : localized.Value;
    }
}
