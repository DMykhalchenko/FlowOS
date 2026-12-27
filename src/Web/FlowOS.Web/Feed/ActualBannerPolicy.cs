// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// Which class the two banners at the top of «Актуальне» speak about, decided apart from the page (#8762, boards ActualSoon / ActualAlarm, DEC-266, DEC-273).
public static class ActualBannerPolicy
{
    // The student's next booked class that begins within the person's threshold (#7371, DEC-273; «off» gives none). A class in an alarm is the alarm card's, not a countdown's; a cancelled, draft or moved-pending one is not
    // a class the student is about to attend.
    public static FeedEventItemDto? Soon(IEnumerable<IFeedItem> items, DateTimeOffset now, IReadOnlySet<Guid> hiddenSlots, CountdownThreshold threshold) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && !i.Cancelled && !i.Draft && !i.InAlarm && !i.MovedPending && !hiddenSlots.Contains(i.SlotId)
                        && i.StartUtc > now && i.StartUtc - now <= TimeSpan.FromMinutes((int)threshold))
            .OrderBy(i => i.StartUtc)
            .FirstOrDefault();

    // An online class's strip (boards ActualSoonOnline / ActualSoonOnlineWait, D26-C1, D26-K2, #7478): «Приєднатися» once the join window is open, and before it no link —
    // only the time it opens. The window is the DOMAIN's (ScheduleSlot.MeetingLinkUnlockLead, INV-SCH-012), the same one the class sheet reveals its link by; this layer
    // never holds a link, so the strip only decides which of the two words to say.
    public static bool IsOnline(FeedEventItemDto item) => item.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online;

    public static DateTimeOffset JoinOpensAt(FeedEventItemDto item) => item.StartUtc - ScheduleSlot.MeetingLinkUnlockLead;

    public static bool JoinIsOpen(FeedEventItemDto item, DateTimeOffset now) => IsOnline(item) && now >= JoinOpensAt(item);

    // #7362 (board MainAlarm) — the space's alarm, from the host's side: WHEN the longest-running alarm among the space's classes began, or null when none is running. A class that has ended
    // says nothing about now. Not hidden per class and not limited to a booking — the host answers for every class of the space. The studio cell holds either projection of a class
    // (the feed row of the class-row flag, or the slot row), so both are read.
    public static DateTimeOffset? SpaceAlarm(IEnumerable<IFeedItem> items, DateTimeOffset now)
    {
        var fromRows = items.OfType<FeedEventItemDto>()
            .Where(i => i.InAlarm && i.EndUtc > now)
            .Select(i => i.AlarmSince ?? i.StartUtc);
        var fromSlots = items.OfType<SlotFeedItem>()
            .Where(i => i.Slot.Status == nameof(ScheduleSlotStatus.Alarm) && i.Slot.EndUtc > now)
            .Select(i => i.Slot.AlarmSinceUtc ?? i.Slot.StartUtc);
        var all = fromRows.Concat(fromSlots).ToList();
        return all.Count == 0 ? null : all.Min();
    }

    // The alarm card is closed per EPISODE, not per class (DEC-273, D26-K1, #7477): the class plus the moment the alarm began, so a new alarm of the same class shows the card again.
    public static (Guid SlotId, DateTimeOffset SinceUtc) EpisodeOf(FeedEventItemDto item) => (item.SlotId, item.AlarmSince ?? item.StartUtc);

    // A booked class that is in an alarm and has not ended: a slot left in `Alarm` after the class was over says nothing about now.
    public static FeedEventItemDto? Alarm(IEnumerable<IFeedItem> items, DateTimeOffset now, IReadOnlySet<(Guid SlotId, DateTimeOffset SinceUtc)> hiddenEpisodes) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && i.InAlarm && i.EndUtc > now && !hiddenEpisodes.Contains(EpisodeOf(i)))
            .OrderBy(i => i.StartUtc)
            .FirstOrDefault();

    // The text a route is searched from: the STUDIO's address (answer 13 — never the name of a hall), nothing when the studio gave none. An online class happens nowhere a map
    // could show (#6978), so it has none either.
    public static string? PlaceText(FeedEventItemDto item) =>
        item.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online || string.IsNullOrWhiteSpace(item.StudioAddress)
            ? null
            : item.StudioAddress.Trim();
}
