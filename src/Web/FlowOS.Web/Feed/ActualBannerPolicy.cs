// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Which class the two banners at the top of «Актуальне» speak about, decided apart from the page (#8762, boards ActualSoon / ActualAlarm, DEC-266, DEC-273).
public static class ActualBannerPolicy
{
    public const int SoonThresholdMinutes = 60;

    // The student's next booked class that begins within the threshold. A class in an alarm is the alarm card's, not a countdown's; a cancelled, draft or moved-pending one is not
    // a class the student is about to attend.
    public static FeedEventItemDto? Soon(IEnumerable<IFeedItem> items, DateTimeOffset now, Guid? hiddenSlot) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && !i.Cancelled && !i.Draft && !i.InAlarm && !i.MovedPending && i.SlotId != hiddenSlot
                        && i.StartUtc > now && i.StartUtc - now <= TimeSpan.FromMinutes(SoonThresholdMinutes))
            .OrderBy(i => i.StartUtc)
            .FirstOrDefault();

    // A booked class that is in an alarm and has not ended: a slot left in `Alarm` after the class was over says nothing about now.
    public static FeedEventItemDto? Alarm(IEnumerable<IFeedItem> items, DateTimeOffset now, Guid? hiddenSlot) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && i.InAlarm && i.EndUtc > now && i.SlotId != hiddenSlot)
            .OrderBy(i => i.StartUtc)
            .FirstOrDefault();

    // The text a route is searched from: the hall or city of the class, else the studio. An online class happens nowhere a map could show (#6978), so it has none.
    public static string? PlaceText(FeedEventItemDto item)
    {
        if (item.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online)
            return null;

        var place = string.IsNullOrWhiteSpace(item.Location) ? item.StudioName : item.Location;
        return string.IsNullOrWhiteSpace(place) ? null : place.Trim();
    }
}
