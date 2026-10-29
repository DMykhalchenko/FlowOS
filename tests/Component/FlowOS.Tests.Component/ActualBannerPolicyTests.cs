using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Web.Feed;

namespace FlowOS.Tests.Component;

public sealed class ActualBannerPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto Item(
        string title, DateTimeOffset start, bool booked = true, bool cancelled = false, bool inAlarm = false, bool movedPending = false,
        ClassFormat format = ClassFormat.InPerson, string? location = "Світлий зал", string studio = "Студія", Guid? slot = null) =>
        new(slot ?? Guid.NewGuid(), title, start, start.AddHours(1), studio, "Teacher", BookingId: booked ? Guid.NewGuid() : null, Location: location,
            Format: format, Cancelled: cancelled, InAlarm: inAlarm, MovedPending: movedPending);

    [Fact]
    public void Soon_IsTheNearestBookedClassWithinTheThreshold()
    {
        var near = Item("Near", Now.AddMinutes(20));
        var far = Item("Far", Now.AddMinutes(40));

        Assert.Same(near, ActualBannerPolicy.Soon([far, near], Now, null));
    }

    [Fact]
    public void Soon_IgnoresBeyondTheThreshold_PastAndUnbooked()
    {
        Assert.Null(ActualBannerPolicy.Soon([Item("Late", Now.AddMinutes(61)), Item("Past", Now.AddMinutes(-1)), Item("NotBooked", Now.AddMinutes(10), booked: false)], Now, null));
    }

    [Fact]
    public void Soon_IgnoresCancelledMovedAndAlarmedClasses()
    {
        Assert.Null(ActualBannerPolicy.Soon(
            [Item("C", Now.AddMinutes(10), cancelled: true), Item("M", Now.AddMinutes(10), movedPending: true), Item("A", Now.AddMinutes(10), inAlarm: true)], Now, null));
    }

    [Fact]
    public void Soon_SkipsTheHiddenClass_AndFallsToTheNext()
    {
        var hidden = Item("Hidden", Now.AddMinutes(10));
        var next = Item("Next", Now.AddMinutes(30));

        Assert.Same(next, ActualBannerPolicy.Soon([hidden, next], Now, hidden.SlotId));
    }

    [Fact]
    public void Alarm_IsABookedClassInAnAlarmThatHasNotEnded()
    {
        var running = Item("Running", Now.AddMinutes(-10), inAlarm: true);

        Assert.Same(running, ActualBannerPolicy.Alarm([running, Item("Plain", Now.AddMinutes(-10))], Now, null));
        Assert.Null(ActualBannerPolicy.Alarm([Item("Over", Now.AddHours(-3), inAlarm: true)], Now, null));
        Assert.Null(ActualBannerPolicy.Alarm([running], Now, running.SlotId));
    }

    [Fact]
    public void PlaceText_IsTheHall_ThenTheStudio_AndNothingForAnOnlineClassOrABlankPlace()
    {
        Assert.Equal("Світлий зал", ActualBannerPolicy.PlaceText(Item("A", Now)));
        Assert.Equal("Студія", ActualBannerPolicy.PlaceText(Item("A", Now, location: null)));
        Assert.Null(ActualBannerPolicy.PlaceText(Item("A", Now, format: ClassFormat.Online)));
        Assert.Null(ActualBannerPolicy.PlaceText(Item("A", Now, location: " ", studio: " ")));
    }
}
