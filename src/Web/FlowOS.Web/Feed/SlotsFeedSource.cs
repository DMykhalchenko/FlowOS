// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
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

        var now = DateTimeOffset.UtcNow;
        return slots
            .Select(s => (IEventFeedItem)new SlotFeedItem(s, LocalizeStatus(StatusKey(s.Status, s.StartUtc, now))))
            .ToList();
    }

    // #2802: «Заняття» is a both-halves window — it deliberately shows classes the studio has already run.
    // ScheduleSlotStatus has no terminal state (Draft/BookingOpen/Cancelled only), so a class stays
    // BookingOpen forever and a PAST one kept rendering «Відкрито запис» — advertising open booking for a
    // class that has already started. Booking is closed once the class begins, so a past booking-open slot
    // reads «Запис закрито». This is a display state only: the aggregate is untouched, and the deeper gap —
    // that the public booking path has no time guard and would accept a past slot — is tracked separately.
    internal static string StatusKey(string status, DateTimeOffset startUtc, DateTimeOffset now) =>
        status == nameof(ScheduleSlotStatus.BookingOpen) && startUtc <= now
            ? "SlotStatus.BookingClosed"
            : $"SlotStatus.{status}";

    // ScheduleSlotDto.Status is the raw enum name; it must not reach the UI unlocalized (the leak #2440
    // fixed for payment status).
    private string LocalizeStatus(string key)
    {
        var localized = _localizer[key];
        // Fall back to the trailing segment (the raw status) rather than the full key on a missing resource.
        return localized.ResourceNotFound ? key[(key.IndexOf('.') + 1)..] : localized.Value;
    }
}
