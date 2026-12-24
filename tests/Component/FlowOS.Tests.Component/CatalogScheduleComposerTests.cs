using System.Reflection;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class CatalogScheduleComposerTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);

    private static CatalogClass AClass(int hoursFromNoon, int freePlaces = 5, bool online = false, bool today = true, string title = "Vinyasa")
        => new(Guid.NewGuid(), "studio", "Studio", title, Noon.AddHours(hoursFromNoon), Noon.AddHours(hoursFromNoon + 1), "Maria", 10, freePlaces, 25000, online, today);

    [Fact]
    public void ForSubject_ShowsTheTwoNearestInOrder()
    {
        var later = AClass(30);
        var nearest = AClass(2);
        var second = AClass(5);

        var schedule = CatalogScheduleComposer.ForSubject([later, second, nearest], rental: null);

        Assert.Equal([nearest.SlotId, second.SlotId], schedule.Nearest.Select(c => c.SlotId));
    }

    [Fact]
    public void ForSubject_LimitsTheCardToTwoClasses()
    {
        var schedule = CatalogScheduleComposer.ForSubject(Enumerable.Range(1, 9).Select(i => AClass(i)), rental: null);

        Assert.Equal(CatalogScheduleComposer.NearestLimit, schedule.Nearest.Count);
    }

    [Fact]
    public void ForSubject_CountsEveryClassBeforeTheWeekEnds()
    {
        var classes = new[] { AClass(1), AClass(2), AClass(3), AClass(200) };

        Assert.Equal(3, CatalogScheduleComposer.ForSubject(classes, rental: null, Noon.AddDays(3)).ThisWeek);
        Assert.Equal(0, CatalogScheduleComposer.ForSubject(classes, rental: null).ThisWeek);
    }

    [Fact]
    public void ForSubject_OnlineFlagLooksPastTheTwoShown()
    {
        var schedule = CatalogScheduleComposer.ForSubject([AClass(1), AClass(2), AClass(3, online: true)], rental: null);

        Assert.True(schedule.HasOnline);
        Assert.DoesNotContain(schedule.Nearest, c => c.IsOnline);
    }

    [Fact]
    public void ForSubject_PlacesTodayNeedsATodayClassWithAFreePlace()
    {
        var full = CatalogScheduleComposer.ForSubject([AClass(1, freePlaces: 0)], rental: null);
        var tomorrow = CatalogScheduleComposer.ForSubject([AClass(20, today: false)], rental: null);
        var open = CatalogScheduleComposer.ForSubject([AClass(1, freePlaces: 0), AClass(3, freePlaces: 2)], rental: null);

        Assert.False(full.HasPlacesToday);
        Assert.False(tomorrow.HasPlacesToday);
        Assert.True(open.HasPlacesToday);
    }

    [Fact]
    public void ForSubject_WithNothingIsEmpty()
    {
        var schedule = CatalogScheduleComposer.ForSubject([], rental: null);

        Assert.Empty(schedule.Nearest);
        Assert.False(schedule.HasOnline);
        Assert.False(schedule.HasPlacesToday);
        Assert.Null(schedule.Rental);
    }

    [Theory]
    [InlineData(10, 0, 10)]
    [InlineData(10, 4, 6)]
    [InlineData(10, 10, 0)]
    [InlineData(10, 12, 0)]
    public void FreePlaces_IsCapacityLessConfirmedAndNeverNegative(int capacity, int confirmed, int expected)
        => Assert.Equal(expected, CatalogScheduleComposer.FreePlaces(capacity, confirmed));

    [Fact]
    public void FreeRuns_JoinsConsecutiveFreeHoursAndBreaksOnAnythingElse()
    {
        HallHour H(int hour, HallHourKind kind) => new(Noon.AddHours(hour), kind);
        var hours = new[]
        {
            H(0, HallHourKind.NotOffered), H(1, HallHourKind.Free), H(2, HallHourKind.Free), H(3, HallHourKind.Rented),
            H(4, HallHourKind.Free), H(5, HallHourKind.OwnSchedule), H(6, HallHourKind.Free), H(7, HallHourKind.Free),
        };

        var runs = CatalogScheduleComposer.FreeRuns(hours);

        Assert.Equal(
            [(Noon.AddHours(1), Noon.AddHours(3)), (Noon.AddHours(4), Noon.AddHours(5)), (Noon.AddHours(6), Noon.AddHours(8))],
            runs);
    }

    [Fact]
    public void FreeRuns_OfAFullyBusyDayIsEmpty()
        => Assert.Empty(CatalogScheduleComposer.FreeRuns([new HallHour(Noon, HallHourKind.Rented), new HallHour(Noon.AddHours(1), HallHourKind.OwnSchedule)]));

    // INV-PRIV-003: the shape itself has no place to put a person. A new field named like one fails here before it reaches a page.
    [Fact]
    public void ThePublicShape_HasNoFieldAboutWhoIsBooked()
    {
        var banned = new[] { "client", "student", "booking", "attendee", "participant", "user", "email", "phone", "roster", "waitlist" };
        var types = new[] { typeof(CatalogClass), typeof(CatalogFreeWindow), typeof(CatalogRental), typeof(CatalogSubjectSchedule), typeof(CatalogSchedule) };

        var offenders = types
            .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => $"{t.Name}.{p.Name}"))
            .Where(name => name != $"{nameof(CatalogClass)}.{nameof(CatalogClass.BookingHref)}")
            .Where(name => banned.Any(b => name.Contains(b, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.Empty(offenders);
    }
}
