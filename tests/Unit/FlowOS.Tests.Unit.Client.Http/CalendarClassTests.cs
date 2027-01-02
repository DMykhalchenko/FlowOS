// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13874 — a row of the calendar as plain data.
public sealed class CalendarClassTests
{
    // What the calendar does not read of a feed item. A member added to the item is either carried or named here.
    private static readonly string[] NotCarried =
    [
        nameof(IEventFeedItem.EssenceIsFigure), nameof(IEventFeedItem.ListRow), nameof(IEventFeedItem.MetaIcon), nameof(IEventFeedItem.PersonSlug), nameof(IEventFeedItem.SeriesMore), nameof(IEventFeedItem.StatusSuffix), nameof(IEventFeedItem.StatusTone), nameof(IEventFeedItem.ViewerQueueEntryId),
    ];

    [Fact]
    public void EveryMemberOfAFeedItem_IsCarried_OrLeftOutOnPurpose()
    {
        var carried = typeof(CalendarClass).GetProperties().Select(p => p.Name).ToHashSet();
        var missing = typeof(IEventFeedItem).GetProperties().Select(p => p.Name).Where(name => !carried.Contains(name)).Order().ToList();

        Assert.Equal(NotCarried.Order(), missing);
    }

    [Fact]
    public void ARow_IsTheSame_AfterTheNetworkAndAfterACopy()
    {
        var row = Full();

        var read = JsonSerializer.Deserialize<CalendarClass>(JsonSerializer.Serialize(row, FirstPartyJson.Options), FirstPartyJson.Options)!;
        var copy = CalendarClass.From(row, row.ReflectOn);

        foreach (var property in typeof(CalendarClass).GetProperties())
        {
            Assert.Equal(property.GetValue(row), property.GetValue(read));
            Assert.Equal(property.GetValue(row), property.GetValue(copy));
            // A member left at its default would pass whether or not it is carried.
            Assert.NotEqual(property.GetValue(new CalendarClass { Id = default, Title = "", Kind = default, FeedTime = default, StartUtc = default, EndUtc = default, StudioName = "" }), property.GetValue(row));
        }
    }

    // Every member differs from its default, by its type.
    private static CalendarClass Full()
    {
        var at = new DateTimeOffset(2027, 1, 2, 16, 0, 0, TimeSpan.Zero);
        var row = new CalendarClass { Id = Guid.NewGuid(), Title = "Йога", Kind = FeedItemKind.Schedule, FeedTime = at, StartUtc = at, EndUtc = at.AddHours(1), StudioName = "Простір" };
        foreach (var property in typeof(CalendarClass).GetProperties())
        {
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            property.SetValue(row, type switch
            {
                _ when type == typeof(Guid) => Guid.NewGuid(),
                _ when type == typeof(string) => property.Name,
                _ when type == typeof(DateTimeOffset) => at,
                _ when type == typeof(bool) => !(bool)property.GetValue(row)!,
                _ when type == typeof(int) => 7,
                _ when type == typeof(long) => 30000L,
                _ when type.IsEnum => Enum.GetValues(type).GetValue(1),
                _ => new[] { "Оля" },
            });
        }

        return row;
    }
}
