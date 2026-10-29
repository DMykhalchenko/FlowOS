// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Which class the two banners at the top of «Актуальне» speak about, decided apart from the page (#8762, boards ActualSoon / ActualAlarm, DEC-266, DEC-273).
public static class ActualBannerPolicy
{
    public const int SoonThresholdMinutes = 60;

    // The student's next booked class that begins within the threshold. A class in an alarm is the alarm card's, not a countdown's; a cancelled, draft or moved-pending one is not
    // a class the student is about to attend.
    public static FeedEventItemDto? Soon(IEnumerable<IFeedItem> items, DateTimeOffset now, IReadOnlySet<Guid> hiddenSlots) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && !i.Cancelled && !i.Draft && !i.InAlarm && !i.MovedPending && !hiddenSlots.Contains(i.SlotId)
                        && i.StartUtc > now && i.StartUtc - now <= TimeSpan.FromMinutes(SoonThresholdMinutes))
            .OrderBy(i => i.StartUtc)
            .FirstOrDefault();

    // A booked class that is in an alarm and has not ended: a slot left in `Alarm` after the class was over says nothing about now.
    public static FeedEventItemDto? Alarm(IEnumerable<IFeedItem> items, DateTimeOffset now, IReadOnlySet<Guid> hiddenSlots) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && i.InAlarm && i.EndUtc > now && !hiddenSlots.Contains(i.SlotId))
            .OrderBy(i => i.StartUtc)
            .FirstOrDefault();

    // The text a route is searched from: the STUDIO's address (answer 13 — never the name of a hall), nothing when the studio gave none. An online class happens nowhere a map
    // could show (#6978), so it has none either.
    public static string? PlaceText(FeedEventItemDto item) =>
        item.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online || string.IsNullOrWhiteSpace(item.StudioAddress)
            ? null
            : item.StudioAddress.Trim();
}
