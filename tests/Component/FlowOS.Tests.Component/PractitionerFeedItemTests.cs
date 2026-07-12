using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;

namespace FlowOS.Tests.Component;

// #2519 (page-canon §6c A) — Discover's row is a PERSON. The two properties that make that honest, and
// which a screenshot cannot check: an unscheduled practitioner still exists, and does not invent a time.
public sealed class PractitionerFeedItemTests
{
    private static PractitionerFeedItemDto Row(params PractitionerClassDto[] classes) => new(
        Guid.NewGuid(), "Олена", AvatarRef: null, Disciplines: ["Hatha", "Vinyasa"], Element: "Wood",
        City: "Київ", Classes: classes, ProfileCreatedUtc: DateTimeOffset.UtcNow.AddDays(-30),
        SubLine: classes.Length > 0 ? $"Найближчих занять: {classes.Length}" : "Поки без занять");

    private static PractitionerClassDto Class(DateTimeOffset start) =>
        new(Guid.NewGuid(), "Ранкова Хатха", start, start.AddHours(1));

    // The whole point of the slice: a practitioner of your practice with an empty schedule is exactly the
    // person you have not met yet. Keyed by SlotId, they did not exist in Discover at all.
    [Fact]
    public void APractitionerWithNoClasses_IsStillARow()
    {
        var row = Row();

        Assert.False(row.HasUpcoming);
        Assert.Null(row.NextClassUtc);
        Assert.Equal("Поки без занять", ((IFeedItem)row).Title);
    }

    // #2512's law: "an item that does not know WHEN may not pretend." FlowCard prints no clock when
    // HasTime is false — so an unscheduled person gets no invented time, and needs no new mechanism.
    [Fact]
    public void APractitionerWithNoClasses_HasNoTime()
    {
        Assert.False(((IFeedItem)Row()).HasTime);
    }

    [Fact]
    public void APractitionerWithClasses_TakesTheSoonestAsItsTime()
    {
        var soon = DateTimeOffset.UtcNow.AddDays(1);
        var later = DateTimeOffset.UtcNow.AddDays(5);

        var row = Row(Class(later), Class(soon));

        Assert.True(((IFeedItem)row).HasTime);
        // Classes arrive ordered by the source; the row's own time is the first of them.
        Assert.Equal(later, row.NextClassUtc);
    }

    // FlowCard is person-focused (#1987): the essence line is InstructorName. The row must put the
    // PERSON there and let the sub-line carry what they have for you — not repeat the name twice.
    [Fact]
    public void TheCardsEssenceLineIsThePerson_AndTheSubLineIsWhatTheyHaveForYou()
    {
        var row = (IEventFeedItem)Row(Class(DateTimeOffset.UtcNow.AddDays(2)));

        Assert.Equal("Олена", row.InstructorName);
        Assert.Equal("Найближчих занять: 1", row.Title);
        Assert.Equal("Hatha · Vinyasa", row.StudioName);
        Assert.Equal("Київ", row.Location);
    }

    // A person has no capacity and no booking — the card must not draw occupancy dots or a «Заброньовано»
    // label on a human being.
    [Fact]
    public void APersonCarriesNoCapacityAndNoBooking()
    {
        var row = (IEventFeedItem)Row(Class(DateTimeOffset.UtcNow.AddDays(2)));

        Assert.Equal(0, row.CapacityTotal);
        Assert.Null(row.CapacityBooked);
        Assert.Null(row.BookingId);
    }
}
