// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// When the hint after a class speaks, and in which tone (spec FlowWaiterMascot), decided apart from the page.
public static class WaiterHintPolicy
{
    // One class at a time, the last one that ended. «Сподобалось?» is asked only of a person whose attendance the leader has recorded.
    public static FeedEventItemDto? Ended(IEnumerable<IFeedItem> items, DateTimeOffset now) =>
        items.OfType<FeedEventItemDto>()
            .Where(i => i.BookingId is not null && !i.Cancelled && i.EndUtc <= now)
            .OrderByDescending(i => i.EndUtc)
            .FirstOrDefault() is { PastMark: ViewerAttendanceMark.Attended } last ? last : null;

    public static bool IsResting(IEnumerable<HiddenBannerDto> hidden, DateTimeOffset now) =>
        hidden.Any(h => h.Kind == HiddenBannerKind.WaiterHint && now - h.HiddenAtUtc < PlatformHiddenBanner.WaiterHintRest);

    // A «Довіра» request or an air alarm takes the hint away: they matter more, and the question would be out of place.
    public static bool MayShow(IEnumerable<IFeedItem> items, DateTimeOffset now, bool reflectionPending, bool alarmNear)
    {
        var rows = items as IReadOnlyCollection<IFeedItem> ?? [.. items];
        return !reflectionPending && !alarmNear
            && !rows.Any(i => i.Kind == FeedItemKind.Trust)
            && ActualBannerPolicy.Alarm(rows, now, new HashSet<(Guid, DateTimeOffset)>()) is null;
    }

    // Calm unless every discipline of the class is known and none is sensitive.
    public static FlowWaiterTone Tone(IDisciplineTaxonomyReader taxonomy, params string?[] disciplines)
    {
        var named = disciplines.Where(d => !string.IsNullOrWhiteSpace(d)).ToList();
        return named.Count > 0 && named.All(d => taxonomy.GetAll().Any(e => string.Equals(e.Name, d, StringComparison.OrdinalIgnoreCase) && !e.Sensitive))
            ? FlowWaiterTone.Playful
            : FlowWaiterTone.Calm;
    }
}
