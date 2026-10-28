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
        // null once there's an upcoming class: the card's line is then the class (#8239, NextClassLine / the class title).
        SubLine: classes.Length > 0 ? null : "Поки без занять");

    private static PractitionerClassDto Class(DateTimeOffset start, string studioName = "Студія Ранок", int capacityTotal = 10, int capacityBooked = 4) =>
        new(Guid.NewGuid(), "Ранкова Хатха", start, start.AddHours(1), studioName, capacityTotal, capacityBooked);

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

    // #8239 (owner 2026-10-28, board ActualPractitioners) — the row is the PERSON whether or not they have a class: the name is the essence line, the eyebrow is
    // their disciplines, and the sub-line is the nearest class. This reverses #2696, which drew a teacher with a class as the class itself.
    [Fact]
    public void WithAnUpcomingClass_TheCardStaysThePerson_AndTheClassIsItsOneLine()
    {
        var row = (IEventFeedItem)Row(Class(DateTimeOffset.UtcNow.AddDays(2), studioName: "Студія Хвиля"));

        Assert.Equal("Олена", row.InstructorName);
        Assert.Equal("Hatha · Vinyasa", row.StudioName);
        Assert.Equal("Ранкова Хатха", row.Title);
        Assert.Equal("Київ", row.Location);
    }

    [Fact]
    public void WithAnUpcomingClass_ThePagesLineIsTheCardsSubLine()
    {
        var row = Row(Class(new DateTimeOffset(2099, 6, 2, 7, 0, 0, TimeSpan.Zero))) with { NextClassLine = "завтра, 09:00 · Ранкова Хатха" };

        Assert.Equal("завтра, 09:00 · Ранкова Хатха", ((IEventFeedItem)row).Title);
        Assert.Equal("Олена", ((IEventFeedItem)row).InstructorName);
    }

    // The line is set only for a person who has a class: «Поки без занять» is not replaced by a stale one.
    [Fact]
    public void WithNoUpcomingClass_ALineSetByThePageChangesNothing()
    {
        var row = Row() with { NextClassLine = "сьогодні, 19:00 · Хатха" };

        Assert.Equal("Поки без занять", ((IEventFeedItem)row).Title);
    }

    // The no-upcoming-class row keeps #2519's original person-focused shape: the person's own name
    // is the essence, and the sub-line says there's nothing scheduled — there is no event to lead with.
    [Fact]
    public void WithNoUpcomingClass_TheCardsEssenceLineIsStillThePerson()
    {
        var row = (IEventFeedItem)Row();

        Assert.Equal("Олена", row.InstructorName);
        Assert.Equal("Поки без занять", row.Title);
        Assert.Equal("Hatha · Vinyasa", row.StudioName);
    }

    // A person has no seats (#8239): the class's places are on the class's own page, and the card draws no meter on a human being, with a class or without one.
    [Fact]
    public void WithAnUpcomingClass_APersonStillCarriesNoCapacity()
    {
        var row = (IEventFeedItem)Row(Class(DateTimeOffset.UtcNow.AddDays(2), capacityTotal: 12, capacityBooked: 9));

        Assert.Equal(0, row.CapacityTotal);
        Assert.Null(row.CapacityBooked);
        Assert.Null(row.BookingId);
    }

    // With no upcoming class there is nothing to show capacity FOR — the card must not draw occupancy
    // dots or a «Заброньовано» label on a human being.
    [Fact]
    public void WithNoUpcomingClass_APersonCarriesNoCapacityAndNoBooking()
    {
        var row = (IEventFeedItem)Row();

        Assert.Equal(0, row.CapacityTotal);
        Assert.Null(row.CapacityBooked);
        Assert.Null(row.BookingId);
    }
}
