using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-452, D52-K24 (#13678): when the hint after a class may speak, and in which tone.
public sealed class WaiterHintPolicyTests
{
    private static readonly DateTimeOffset Now = new(2099, 10, 12, 16, 0, 0, TimeSpan.Zero);

    private static FeedEventItemDto Row(int endedMinutesAgo, ViewerAttendanceMark mark = ViewerAttendanceMark.Attended) =>
        new(Guid.NewGuid(), "Guitar", Now.AddMinutes(-endedMinutesAgo - 60), Now.AddMinutes(-endedMinutesAgo), "Studio", "Leader", BookingId: Guid.NewGuid(), PastMark: mark);

    [Fact]
    public void Ended_IsTheLastClassThatIsOver()
    {
        var earlier = Row(200);
        var last = Row(10);

        Assert.Same(last, WaiterHintPolicy.Ended([earlier, last, Row(-30)], Now));
    }

    [Theory]
    [InlineData(ViewerAttendanceMark.Missed)]
    [InlineData(ViewerAttendanceMark.Unknown)]
    public void AClassThePersonIsNotRecordedAt_IsNotAskedAbout_NorIsTheOneBeforeIt(ViewerAttendanceMark mark) =>
        Assert.Null(WaiterHintPolicy.Ended([Row(200), Row(10, mark)], Now));

    [Fact]
    public void ACancelledClass_IsNotAskedAbout() =>
        Assert.Null(WaiterHintPolicy.Ended([Row(10) with { Cancelled = true }], Now));

    [Theory]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public void AClosedHint_RestsForThirtyDays(int daysAgo, bool resting) =>
        Assert.Equal(resting, WaiterHintPolicy.IsResting([new HiddenBannerDto(HiddenBannerKind.WaiterHint, Guid.NewGuid(), null, Now.AddDays(-daysAgo))], Now));

    [Fact]
    public void AnotherClosedBanner_DoesNotSilenceTheHint() =>
        Assert.False(WaiterHintPolicy.IsResting([new HiddenBannerDto(HiddenBannerKind.CountdownStrip, Guid.NewGuid(), null, Now)], Now));

    [Fact]
    public void ATrustRequestOrAnAlarm_TakesTheHintAway()
    {
        var plain = Row(10);
        Assert.True(WaiterHintPolicy.MayShow([plain], Now, reflectionPending: false, alarmNear: false));

        Assert.False(WaiterHintPolicy.MayShow([plain], Now, reflectionPending: true, alarmNear: false));
        Assert.False(WaiterHintPolicy.MayShow([plain], Now, reflectionPending: false, alarmNear: true));
        Assert.False(WaiterHintPolicy.MayShow([plain, new TrustReflectionFeedItem(Guid.NewGuid(), Guid.NewGuid(), "Guitar", "Studio", Now)], Now, false, false));
        Assert.False(WaiterHintPolicy.MayShow([plain, Row(-60) with { InAlarm = true, AlarmSince = Now.AddMinutes(-3) }], Now, false, false));
    }

    [Theory]
    [InlineData("guitar", null, FlowWaiterTone.Playful)]
    [InlineData("Guitar", "Yoga", FlowWaiterTone.Playful)]
    [InlineData("Guitar", "First aid", FlowWaiterTone.Calm)]
    [InlineData("First aid", null, FlowWaiterTone.Calm)]
    [InlineData("Something new", null, FlowWaiterTone.Calm)]
    [InlineData(null, null, FlowWaiterTone.Calm)]
    public void TheToneIsPlayful_OnlyWhenEveryDisciplineIsKnownAndNotSensitive(string? first, string? second, FlowWaiterTone tone)
    {
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns(
        [
            new DisciplineTaxonomyEntry("Guitar", "Wood"),
            new DisciplineTaxonomyEntry("Yoga", "Earth"),
            new DisciplineTaxonomyEntry("First aid", "Fire", Sensitive: true),
        ]);

        Assert.Equal(tone, WaiterHintPolicy.Tone(taxonomy, first, second));
    }
}
