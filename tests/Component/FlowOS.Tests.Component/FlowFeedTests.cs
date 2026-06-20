using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class FlowFeedTests : FlowOSTestContext
{
    [Fact]
    public async Task FlowFeed_WithItems_RendersGroupedCards()
    {
        var now = DateTimeOffset.UtcNow;
        var items = new[]
        {
            MakeItem(Guid.NewGuid(), "Morning Flow", now.AddHours(1), "Studio A"),
            MakeItem(Guid.NewGuid(), "Evening Yin",  now.AddHours(8), "Studio A"),
        };

        var cut = Render<FlowFeed<TestFeedItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestFeedItem>>(items)));

        await cut.WaitForStateAsync(() => cut.FindAll(".fc-card").Count == 2);

        Assert.Equal(2, cut.FindAll(".fc-card").Count);
        Assert.NotEmpty(cut.FindAll(".ff-day-hdr"));
    }

    [Fact]
    public async Task FlowFeed_EmptyResult_ShowsEmptyMessage()
    {
        var cut = Render<FlowFeed<TestFeedItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestFeedItem>>(Array.Empty<TestFeedItem>()))
            .Add(c => c.EmptyMessage, "Nothing here."));

        await cut.WaitForStateAsync(() =>
            cut.Markup.Contains("Nothing here.", StringComparison.Ordinal));

        Assert.Contains("Nothing here.", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FlowFeed_LoadError_ShowsRetryButton()
    {
        var cut = Render<FlowFeed<TestFeedItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromException<IReadOnlyList<TestFeedItem>>(new InvalidOperationException("fail"))));

        await cut.WaitForStateAsync(() => cut.FindAll(".ff-retry").Count == 1);

        Assert.Single(cut.FindAll(".ff-retry"));
    }

    [Fact]
    public async Task FlowFeed_BookedItem_ShowsBookedBadge()
    {
        var bookingId = Guid.NewGuid();
        var items = new[] { MakeItem(Guid.NewGuid(), "Booked Class", DateTimeOffset.UtcNow.AddHours(1), "Studio B", bookingId: bookingId) };

        var cut = Render<FlowFeed<TestFeedItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestFeedItem>>(items)));

        await cut.WaitForStateAsync(() => cut.FindAll(".fc-card--booked").Count == 1);

        Assert.Single(cut.FindAll(".fc-card--booked"));
        Assert.Single(cut.FindAll(".fc-booked-badge"));
    }

    [Fact]
    public async Task FlowFeed_WoodElement_HasWoodClass()
    {
        var items = new[] { MakeItem(Guid.NewGuid(), "Vinyasa", DateTimeOffset.UtcNow.AddHours(1), "Dojo", element: "wood") };

        var cut = Render<FlowFeed<TestFeedItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestFeedItem>>(items)));

        await cut.WaitForStateAsync(() => cut.FindAll(".fc-card--wood").Count == 1);

        Assert.Single(cut.FindAll(".fc-card--wood"));
    }

    [Fact]
    public async Task FlowFeed_CapacityBooked_ShowsFilledDots()
    {
        var items = new[] { MakeItem(Guid.NewGuid(), "Flow", DateTimeOffset.UtcNow.AddHours(1), "Studio", capacityTotal: 10, capacityBooked: 5) };

        var cut = Render<FlowFeed<TestFeedItem>>(p => p
            .Add(c => c.LoadItems, (_, _) =>
                Task.FromResult<IReadOnlyList<TestFeedItem>>(items)));

        await cut.WaitForStateAsync(() => cut.FindAll(".fc-dot--on").Count > 0);

        var filledDots = cut.FindAll(".fc-dot--on");
        Assert.Equal(3, filledDots.Count); // Math.Round(6 * 5/10) = 3
    }

    private static TestFeedItem MakeItem(
        Guid id, string title, DateTimeOffset start, string studio,
        Guid? bookingId = null, string? element = null,
        int capacityTotal = 0, int? capacityBooked = null)
        => new(id, title, start, start.AddHours(1), studio, element, capacityTotal, capacityBooked, bookingId);

    private sealed record TestFeedItem(
        Guid Id,
        string Title,
        DateTimeOffset StartUtc,
        DateTimeOffset EndUtc,
        string StudioName,
        string? DisciplineElement,
        int CapacityTotal,
        int? CapacityBooked,
        Guid? BookingId) : IEventFeedItem
    {
        DateTimeOffset IFeedItem.FeedTime       => StartUtc;
        string? IFeedItem.AccentElement         => DisciplineElement;
        string? IEventFeedItem.InstructorName   => null;
        string? IEventFeedItem.InstructorPhotoUrl => null;
        string? IEventFeedItem.StudioPhotoUrl   => null;
        string? IEventFeedItem.Location         => null;
    }

}
