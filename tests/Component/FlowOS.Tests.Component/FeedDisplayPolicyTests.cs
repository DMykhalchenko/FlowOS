using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #3192 — a feed cell that is still loading must not paint its empty-state. Before the fix FeedPage's
// top render branch was `Loading && skeletonArmed`, so the pre-skeleton window (0–150ms, longer over a
// slow circuit) fell through to the «порожньо»/assist branch and an initial load flashed an empty feed
// before its rows arrived. These lock the decision FeedPage delegates to FeedDisplayPolicy.
public sealed class FeedDisplayPolicyTests
{
    // THE regression guard. A still-loading cell with no prior rows, BEFORE the skeleton arms, is a
    // loading placeholder — so the branch is taken and the empty-state below is never reached. The old
    // `Loading && skeletonArmed` returned false here, which is exactly how the empty-state leaked in.
    [Fact]
    public void AnEmptyCellStillLoading_IsAPlaceholder_EvenBeforeTheSkeletonArms()
    {
        Assert.True(FeedDisplayPolicy.ShowsLoadingPlaceholder(FeedState.Loading, skeletonArmed: false, itemCount: 0));
    }

    // #2711 — a switch that still holds its previous rows is NOT a placeholder: it keeps showing that
    // content until the new rows land, so the swap is seamless with no blank flash.
    [Fact]
    public void ASwitchStillHoldingPriorRows_IsNotAPlaceholder_BeforeTheSkeletonArms()
    {
        Assert.False(FeedDisplayPolicy.ShowsLoadingPlaceholder(FeedState.Loading, skeletonArmed: false, itemCount: 5));
    }

    // Once the delay arms, the placeholder holds whether or not prior rows exist — a slow load/switch
    // both get the skeleton.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void OnceTheSkeletonArms_ALoadingCellIsAPlaceholder_WithOrWithoutPriorRows(int itemCount)
    {
        Assert.True(FeedDisplayPolicy.ShowsLoadingPlaceholder(FeedState.Loading, skeletonArmed: true, itemCount: itemCount));
    }

    // A LOADED cell is never a placeholder — empty or not, it renders its real state (the empty-state,
    // or its rows). The empty «порожньо» belongs here and nowhere else.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void ALoadedCell_IsNeverAPlaceholder(int itemCount)
    {
        Assert.False(FeedDisplayPolicy.ShowsLoadingPlaceholder(FeedState.Loaded, skeletonArmed: false, itemCount: itemCount));
    }

    [Fact]
    public void AnErroredCell_IsNeverAPlaceholder()
    {
        Assert.False(FeedDisplayPolicy.ShowsLoadingPlaceholder(FeedState.Error, skeletonArmed: false, itemCount: 0));
    }

    // #2711 anti-flash — inside the placeholder, the skeleton paints only once the delay has armed, so a
    // load finishing under the delay shows a blank cell rather than a one-frame skeleton flash.
    [Fact]
    public void TheSkeletonPaintsOnlyOnceArmed_ThePreDelayWindowIsBlank()
    {
        Assert.False(FeedDisplayPolicy.ShowsSkeleton(FeedState.Loading, skeletonArmed: false, itemCount: 0));
        Assert.True(FeedDisplayPolicy.ShowsSkeleton(FeedState.Loading, skeletonArmed: true, itemCount: 0));
    }

    [Fact]
    public void TheSkeletonNeverPaints_OutsideALoad()
    {
        Assert.False(FeedDisplayPolicy.ShowsSkeleton(FeedState.Loaded, skeletonArmed: true, itemCount: 0));
        Assert.False(FeedDisplayPolicy.ShowsSkeleton(FeedState.Error, skeletonArmed: true, itemCount: 0));
    }

    // #6388 — the period-narrowed line sits at the list's «зараз» end. Cells render later-first, so under a
    // forward period (rows ahead of «зараз») the nearest row is the LAST one and the line goes to the bottom…
    [Fact]
    public void PeriodLine_UnderAForwardPeriod_OnALaterFirstList_SitsAtTheEnd()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.True(FeedDisplayPolicy.PeriodLineAtEnd([Row(now.AddDays(5)), Row(now.AddDays(2)), Row(now.AddHours(3))], now));
    }

    // …and under a backward period (rows behind «зараз», e.g. «Клієнти») the nearest row is the FIRST one,
    // so the same rule puts it at the top. The two cases are each other's control.
    [Fact]
    public void PeriodLine_UnderABackwardPeriod_OnALaterFirstList_SitsAtTheStart()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.False(FeedDisplayPolicy.PeriodLineAtEnd([Row(now.AddHours(-3)), Row(now.AddDays(-2)), Row(now.AddDays(-5))], now));
    }

    private static SlotFeedItem Row(DateTimeOffset at) =>
        new(new ScheduleSlotDto(Guid.NewGuid(), "Клас", at, at.AddHours(1), 10, "BookingOpen", InstructorActorId: null, InstructorDisplayName: ""), "BookingOpen");
}
