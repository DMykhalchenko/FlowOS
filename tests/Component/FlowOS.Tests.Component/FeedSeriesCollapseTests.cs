using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #6833 — «Актуальне» shows a repeated tracked class once: its nearest occurrence, with «ще N».
public sealed class FeedSeriesCollapseTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly IReadOnlySet<Guid> NoneKept = new HashSet<Guid>();

    private static FeedEventItemDto Slot(string title, string teacher, int daysAhead, string studio = "Studio A", Guid? id = null) =>
        new(id ?? Guid.NewGuid(), title, Now.AddDays(daysAhead), Now.AddDays(daysAhead).AddHours(1), studio, teacher);

    [Fact]
    public void RepeatedClassOfOneTeacher_FoldsToTheNextOccurrenceWithAMoreCount()
    {
        var next = Slot("Hatha", "Olena", 1);
        var tracked = new List<IEventFeedItem> { Slot("Hatha", "Olena", 5), next, Slot("Hatha", "Olena", 3) };

        var folded = FeedSeriesCollapse.Collapse(tracked, NoneKept);

        var row = Assert.Single(folded);
        Assert.Equal(next.SlotId, row.Id);
        Assert.Equal(2, row.SeriesMore);
    }

    [Fact]
    public void DifferentClassesOrTeachers_AreDifferentSeries()
    {
        var tracked = new List<IEventFeedItem>
        {
            Slot("Hatha", "Olena", 1), Slot("Vinyasa", "Olena", 2), Slot("Hatha", "Ihor", 3), Slot("Hatha", "Olena", 4, studio: "Studio B"),
        };

        var folded = FeedSeriesCollapse.Collapse(tracked, NoneKept);

        Assert.Equal(4, folded.Count);
        Assert.All(folded, r => Assert.Equal(0, r.SeriesMore));
    }

    [Fact]
    public void ASingleOccurrence_CarriesNoHint()
    {
        var folded = FeedSeriesCollapse.Collapse([Slot("Hatha", "Olena", 2)], NoneKept);

        Assert.Equal(0, Assert.Single(folded).SeriesMore);
    }

    // «Актуальне is commitment»: a tracked occurrence the student booked is exempt and never hidden.
    [Fact]
    public void ABookedOccurrence_IsNeverFolded()
    {
        var booked = Slot("Hatha", "Olena", 4);
        var tracked = new List<IEventFeedItem> { Slot("Hatha", "Olena", 1), Slot("Hatha", "Olena", 2), booked };

        var folded = FeedSeriesCollapse.Collapse(tracked, new HashSet<Guid> { booked.SlotId });

        Assert.Equal(2, folded.Count);
        Assert.Contains(folded, r => r.Id == booked.SlotId && r.SeriesMore == 0);
        Assert.Contains(folded, r => r.StartUtc == Now.AddDays(1) && r.SeriesMore == 1);
    }

    [Fact]
    public void TheFeedWindow_StartsAtNow_AndOnlyThatWindowIsRecognised()
    {
        Assert.True(FeedWindowPolicy.StartsAtNow(DateTimeOffset.UtcNow));
        Assert.False(FeedWindowPolicy.StartsAtNow(DateTimeOffset.UtcNow.AddDays(-30)));
        Assert.False(FeedWindowPolicy.StartsAtNow(DateTimeOffset.UtcNow.AddDays(30)));
    }
}
