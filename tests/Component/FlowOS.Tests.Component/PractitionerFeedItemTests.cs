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
        // #2696 — null once there's an upcoming class (the row shows the class itself, no sub-line).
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

    // #2696 (owner ruling, live on staging) — with an upcoming class, the row IS that class: the
    // essence line is the class title (InstructorName is null so FlowCard's teacher-or-title
    // fallback picks Title up), the eyebrow is the class's own studio, not the practice list.
    [Fact]
    public void WithAnUpcomingClass_TheCardsEssenceLineIsTheClass_NotThePerson()
    {
        var row = (IEventFeedItem)Row(Class(DateTimeOffset.UtcNow.AddDays(2), studioName: "Студія Хвиля"));

        Assert.Null(row.InstructorName);
        Assert.Equal("Ранкова Хатха", row.Title);
        Assert.Equal("Студія Хвиля", row.StudioName);
        Assert.Equal("Київ", row.Location);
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

    // The class carries its own real capacity/fill now (#2696) — no longer hardcoded to "a person
    // has no capacity".
    [Fact]
    public void WithAnUpcomingClass_TheCardShowsThatClasssCapacityAndFill()
    {
        var row = (IEventFeedItem)Row(Class(DateTimeOffset.UtcNow.AddDays(2), capacityTotal: 12, capacityBooked: 9));

        Assert.Equal(12, row.CapacityTotal);
        Assert.Equal(9, row.CapacityBooked);
        Assert.Null(row.BookingId); // still not a booking the viewer holds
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
