using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

public sealed class ActualBannerPolicyTests
{
    private static readonly IReadOnlySet<Guid> NoneHidden = new HashSet<Guid>();
    private static readonly IReadOnlySet<(Guid, DateTimeOffset)> NoneHiddenEpisodes = new HashSet<(Guid, DateTimeOffset)>();

    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto Item(
        string title, DateTimeOffset start, bool booked = true, bool cancelled = false, bool inAlarm = false, bool movedPending = false,
        ClassFormat format = ClassFormat.InPerson, string? location = "Світлий зал", string? address = "вул. Сагайдачного, 12, Київ", Guid? slot = null) =>
        new(slot ?? Guid.NewGuid(), title, start, start.AddHours(1), "Студія", "Teacher", BookingId: booked ? Guid.NewGuid() : null, Location: location,
            Format: format, Cancelled: cancelled, InAlarm: inAlarm, MovedPending: movedPending, StudioAddress: address);

    [Fact]
    public void Soon_IsTheNearestBookedClassWithinTheThreshold()
    {
        var near = Item("Near", Now.AddMinutes(20));
        var far = Item("Far", Now.AddMinutes(40));

        Assert.Same(near, ActualBannerPolicy.Soon([far, near], Now, NoneHidden, CountdownThreshold.Minutes60));
    }

    [Fact]
    public void Soon_IgnoresBeyondTheThreshold_PastAndUnbooked()
    {
        Assert.Null(ActualBannerPolicy.Soon([Item("Late", Now.AddMinutes(61)), Item("Past", Now.AddMinutes(-1)), Item("NotBooked", Now.AddMinutes(10), booked: false)], Now, NoneHidden, CountdownThreshold.Minutes60));
    }

    [Theory]
    [InlineData(CountdownThreshold.Off, 1, false)]
    [InlineData(CountdownThreshold.Minutes15, 16, false)]
    [InlineData(CountdownThreshold.Minutes15, 15, true)]
    [InlineData(CountdownThreshold.Minutes30, 30, true)]
    public void Soon_FollowsThePersonsThreshold(CountdownThreshold threshold, int minutesAhead, bool shown) =>
        Assert.Equal(shown, ActualBannerPolicy.Soon([Item("X", Now.AddMinutes(minutesAhead))], Now, NoneHidden, threshold) is not null);

    [Fact]
    public void Soon_IgnoresCancelledMovedAndAlarmedClasses()
    {
        Assert.Null(ActualBannerPolicy.Soon(
            [Item("C", Now.AddMinutes(10), cancelled: true), Item("M", Now.AddMinutes(10), movedPending: true), Item("A", Now.AddMinutes(10), inAlarm: true)], Now, NoneHidden, CountdownThreshold.Minutes60));
    }

    [Fact]
    public void Soon_SkipsTheHiddenClass_AndFallsToTheNext()
    {
        var hidden = Item("Hidden", Now.AddMinutes(10));
        var next = Item("Next", Now.AddMinutes(30));

        Assert.Same(next, ActualBannerPolicy.Soon([hidden, next], Now, new HashSet<Guid> { hidden.SlotId }, CountdownThreshold.Minutes60));
    }

    [Fact]
    public void JoinIsOpen_OnlyForAnOnlineClass_FromTheDomainsUnlockLead()
    {
        var lead = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.MeetingLinkUnlockLead;
        var online = Item("Online", Now.AddMinutes(45), format: ClassFormat.Online);

        Assert.Equal(online.StartUtc - lead, ActualBannerPolicy.JoinOpensAt(online));
        Assert.False(ActualBannerPolicy.JoinIsOpen(online, online.StartUtc - lead - TimeSpan.FromSeconds(1)));
        Assert.True(ActualBannerPolicy.JoinIsOpen(online, online.StartUtc - lead));
        Assert.False(ActualBannerPolicy.JoinIsOpen(Item("InPerson", Now.AddMinutes(5)), Now));
    }

    [Fact]
    public void Alarm_IsABookedClassInAnAlarmThatHasNotEnded()
    {
        var running = Item("Running", Now.AddMinutes(-10), inAlarm: true);

        Assert.Same(running, ActualBannerPolicy.Alarm([running, Item("Plain", Now.AddMinutes(-10))], Now, NoneHiddenEpisodes));
        Assert.Null(ActualBannerPolicy.Alarm([Item("Over", Now.AddHours(-3), inAlarm: true)], Now, NoneHiddenEpisodes));
        Assert.Null(ActualBannerPolicy.Alarm([running], Now, new HashSet<(Guid, DateTimeOffset)> { ActualBannerPolicy.EpisodeOf(running) }));
    }

    [Fact]
    public void Alarm_ANewEpisodeOfAClassWhoseCardWasClosed_ShowsTheCardAgain()
    {
        var slot = Guid.NewGuid();
        var first = Item("Running", Now.AddMinutes(-40), inAlarm: true, slot: slot) with { AlarmSince = Now.AddMinutes(-30) };
        var next = first with { AlarmSince = Now.AddMinutes(-5) };
        var closed = new HashSet<(Guid, DateTimeOffset)> { ActualBannerPolicy.EpisodeOf(first) };

        Assert.Null(ActualBannerPolicy.Alarm([first], Now, closed));
        Assert.Same(next, ActualBannerPolicy.Alarm([next], Now, closed));
    }

    [Fact]
    public void PlaceText_IsTheStudiosAddress_NeverTheHall_AndNothingForAnOnlineClassOrAStudioWithoutOne()
    {
        Assert.Equal("вул. Сагайдачного, 12, Київ", ActualBannerPolicy.PlaceText(Item("A", Now)));
        Assert.Null(ActualBannerPolicy.PlaceText(Item("A", Now, address: null)));
        Assert.Null(ActualBannerPolicy.PlaceText(Item("A", Now, address: " ")));
        Assert.Null(ActualBannerPolicy.PlaceText(Item("A", Now, format: ClassFormat.Online)));
    }

    [Fact]
    public void AddressLine_JoinsStreetAndCity_AndIsNullWithNeither()
    {
        Assert.Equal("вул. А, 1, Київ", FlowOS.Web.Booking.StudentBookingClient.AddressLine("вул. А, 1", "Київ"));
        Assert.Equal("Київ", FlowOS.Web.Booking.StudentBookingClient.AddressLine(null, " Київ "));
        Assert.Null(FlowOS.Web.Booking.StudentBookingClient.AddressLine(" ", null));
        // D52-P8: the space's «Уточнення» follows the address.
        Assert.Equal("вул. А, 1, Київ · 2 поверх", FlowOS.Web.Booking.StudentBookingClient.AddressLine("вул. А, 1", "Київ", "2 поверх"));
    }

    // #7362 (board MainAlarm) — the host's banner speaks about the space's class that has been in an alarm longest and has not ended; booking is not a condition.
    private static SlotFeedItem Slot(string status, DateTimeOffset start, DateTimeOffset? alarmSince = null) =>
        new(new ScheduleSlotDto(Guid.NewGuid(), "Slot", start, start.AddHours(1), 10, status, AlarmSinceUtc: alarmSince), status);

    [Fact]
    public void SpaceAlarm_IsTheMomentTheLongestRunningAlarmBegan_FromEitherProjection_AndIgnoresEndedAndOtherStatuses()
    {
        var older = Slot("Alarm", Now.AddMinutes(-10), alarmSince: Now.AddMinutes(-9));
        var newer = Slot("Alarm", Now.AddMinutes(-30), alarmSince: Now.AddMinutes(-2));
        var ended = Slot("Alarm", Now.AddHours(-3), alarmSince: Now.AddHours(-3));
        var open = Slot("BookingOpen", Now.AddMinutes(-5));
        var row = new FeedEventItemDto(Guid.NewGuid(), "Row", Now.AddMinutes(-20), Now.AddMinutes(40), "Студія", "Teacher", InAlarm: true, AlarmSince: Now.AddMinutes(-15));

        Assert.Equal(Now.AddMinutes(-15), ActualBannerPolicy.SpaceAlarm([newer, ended, open, older, row], Now));
        Assert.Equal(Now.AddMinutes(-9), ActualBannerPolicy.SpaceAlarm([newer, ended, open, older], Now));
        Assert.Null(ActualBannerPolicy.SpaceAlarm([ended, open], Now));
    }
}
