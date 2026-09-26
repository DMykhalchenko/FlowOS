// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// «Заняття» (#2532, epic #2473) — every class of the studio, ANY status, replacing the retired
// /admin/schedule list. This is not a re-projection of an existing view: the studio's «Розклад» cell shows
// only booking-open slots that have an instructor, so a DRAFT class is invisible in the feed entirely.
// Folding the admin list away without this source would have left the studio blind to the classes it has
// not opened yet. Since #6269 it feeds the «Чернетки» (draftsOnly) and «Усі» sub-views of «Розклад».
internal sealed class SlotsFeedSource
{
    private readonly IScheduleAdminClient _schedule;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;

    public SlotsFeedSource(IScheduleAdminClient schedule, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar)
    {
        _schedule = schedule;
        _localizer = localizer;
        _personAvatar = personAvatar;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken, bool draftsOnly = false)
    {
        var slots = await _schedule
            .GetSlotsInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);
        if (draftsOnly)
            slots = [.. slots.Where(s => s.Status == nameof(ScheduleSlotStatus.Draft))];

        var faces = await _personAvatar
            .GetManyAsync(
                [.. slots.Where(s => s.InstructorActorId.HasValue).Select(s => new PlatformActorId(s.InstructorActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        var now = DateTimeOffset.UtcNow;
        return slots
            .Select(s => (IEventFeedItem)new SlotFeedItem(
                s, LocalizeStatus(StatusKey(s.Status, s.StartUtc, now)),
                s.InstructorActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null))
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
