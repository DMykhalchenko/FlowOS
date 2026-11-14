// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #10378 (boards MainAlarmNear, ActualAlarmNear; owner 2026-11-14) — the yellow quiet line is shown on a page that lists a class of a space that is RUNNING now or STARTS within 60 minutes,
// while the space's oblast reads yellow or partial. A class in an alarm itself, cancelled, a draft, moved or online is not one the line speaks about.
public sealed class AlarmNearPolicyTests
{
    private static readonly DateTimeOffset Now = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Kyiv = TenantId.New();
    private static readonly TenantId Lviv = TenantId.New();

    private static IFeedItem Row(TenantId? space, int startsInMinutes, int lengthMinutes = 60, Action<FeedEventItemDtoBuilder>? tweak = null)
    {
        var b = new FeedEventItemDtoBuilder();
        tweak?.Invoke(b);
        return new FeedEventItemDto(Guid.NewGuid(), "Yoga", Now.AddMinutes(startsInMinutes), Now.AddMinutes(startsInMinutes + lengthMinutes), "Студія", "Teacher",
            SpaceId: space?.Value, Cancelled: b.Cancelled, Draft: b.Draft, InAlarm: b.InAlarm, MovedPending: b.MovedPending, Format: b.Format);
    }

    private sealed class FeedEventItemDtoBuilder
    {
        public bool Cancelled { get; set; }
        public bool Draft { get; set; }
        public bool InAlarm { get; set; }
        public bool MovedPending { get; set; }
        public ClassFormat Format { get; set; } = ClassFormat.InPerson;
    }

    private static IFeedItem Slot(TenantId? space, int startsInMinutes, string status = nameof(ScheduleSlotStatus.BookingOpen), string format = "InPerson") =>
        new SlotFeedItem(new ScheduleSlotDto(Guid.NewGuid(), "Slot", Now.AddMinutes(startsInMinutes), Now.AddMinutes(startsInMinutes + 60), 10, status, TenantId: space?.Value, Format: format), status);

    private static readonly IReadOnlyDictionary<Guid, string> Regions = new Dictionary<Guid, string> { [Kyiv.Value] = "Києва", [Lviv.Value] = "Львівської області" };

    [Theory]
    [InlineData(-30, true)]    // running
    [InlineData(0, true)]
    [InlineData(59, true)]
    [InlineData(60, false)]    // starts exactly at the end of the window
    [InlineData(61, false)]
    [InlineData(-61, false)]   // ended a minute ago
    public void OnlyAClassRunningNowOrStartingWithinSixtyMinutes_IsInTheWindow(int startsIn, bool inWindow)
    {
        var items = new[] { Row(Kyiv, startsIn) };

        Assert.Equal(inWindow ? "Києва" : null, AlarmNearPolicy.Region(items, Now, Regions));
        Assert.Equal(inWindow ? [Kyiv.Value] : [], AlarmNearPolicy.SpacesInWindow(items, Now));
    }

    [Fact]
    public void TheEarliestClassInTheWindow_ChoosesTheRegion()
    {
        var items = new[] { Row(Lviv, 40), Row(Kyiv, 10) };

        Assert.Equal("Києва", AlarmNearPolicy.Region(items, Now, Regions));
    }

    [Fact]
    public void ASpaceWithoutARegionOnTheLine_IsPassedOver_ForTheNextOne()
    {
        var items = new[] { Row(Kyiv, 10), Row(Lviv, 40) };
        var onlyLviv = new Dictionary<Guid, string> { [Lviv.Value] = "Львівської області" };

        Assert.Equal("Львівської області", AlarmNearPolicy.Region(items, Now, onlyLviv));
        Assert.Equal(new[] { Kyiv.Value, Lviv.Value }.Order(), AlarmNearPolicy.SpacesInWindow(items, Now).Order());
    }

    [Fact]
    public void AClassThatIsInAnAlarmCancelledADraftMovedOrOnline_IsNotOneTheLineSpeaksAbout()
    {
        var items = new[]
        {
            Row(Kyiv, 10, tweak: b => b.InAlarm = true),
            Row(Kyiv, 10, tweak: b => b.Cancelled = true),
            Row(Kyiv, 10, tweak: b => b.Draft = true),
            Row(Kyiv, 10, tweak: b => b.MovedPending = true),
            Row(Kyiv, 10, tweak: b => b.Format = ClassFormat.Online),
            Slot(Kyiv, 10, nameof(ScheduleSlotStatus.Alarm)),
            Slot(Kyiv, 10, nameof(ScheduleSlotStatus.Cancelled)),
            Slot(Kyiv, 10, nameof(ScheduleSlotStatus.Draft)),
            Slot(Kyiv, 10, format: "Online"),
        };

        Assert.Null(AlarmNearPolicy.Region(items, Now, Regions));
        Assert.Empty(AlarmNearPolicy.SpacesInWindow(items, Now));
    }

    [Fact]
    public void TheHostsOwnSlots_AreReadToo_OpenOrPaused()
    {
        Assert.Equal("Києва", AlarmNearPolicy.Region([Slot(Kyiv, 15)], Now, Regions));
        Assert.Equal("Києва", AlarmNearPolicy.Region([Slot(Kyiv, 15, nameof(ScheduleSlotStatus.Paused))], Now, Regions));
    }

    [Fact]
    public void ARowOfTheSpacesSource_ThatOnlyCarriesStudioTenantId_IsReadToo()
    {
        IFeedItem[] items = [new FeedEventItemDto(Guid.NewGuid(), "Yoga", Now.AddMinutes(10), Now.AddMinutes(70), "Студія", "Teacher", StudioTenantId: Kyiv)];

        Assert.Equal("Києва", AlarmNearPolicy.Region(items, Now, Regions));
    }

    [Fact]
    public void AClassOfNoSpace_AndAPageWithNoClasses_HaveNoLine()
    {
        Assert.Null(AlarmNearPolicy.Region([Row(null, 10), Slot(null, 10)], Now, Regions));
        Assert.Null(AlarmNearPolicy.Region([], Now, Regions));
        Assert.Empty(AlarmNearPolicy.SpacesInWindow([], Now));
    }
}
