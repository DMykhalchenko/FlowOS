using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// §6a-subview (#6263 Principle B, #6267): a retired cell id keeps resolving, a folded cell carries its bound
// sub-views, and a ?view= picks one of them.
public sealed class FeedSubViewTests
{
    [Fact]
    public void ResolveAlias_RetiredMembershipPlansId_LandsOnTheMembershipsCellPlansView()
    {
        Assert.Equal(
            (FeedGroupPolicy.MembershipsId, FeedGroupPolicy.ViewPlans),
            FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.MembershipPlansId, viewId: null));
    }

    [Fact]
    public void ResolveAlias_RetiredId_WinsOverAnyViewTheUrlAlsoCarries()
    {
        Assert.Equal(
            (FeedGroupPolicy.MembershipsId, FeedGroupPolicy.ViewPlans),
            FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.MembershipPlansId, FeedGroupPolicy.ViewIssued));
    }

    [Fact]
    public void ResolveAlias_LiveCellId_PassesThroughWithItsView()
    {
        Assert.Equal(
            (FeedGroupPolicy.MembershipsId, FeedGroupPolicy.ViewPlans),
            FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.MembershipsId, FeedGroupPolicy.ViewPlans));
        Assert.Equal(
            (FeedGroupPolicy.PaymentsId, (string?)null),
            FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.PaymentsId, null));
    }

    [Fact]
    public void FoldSubViews_BothViewsBound_BecomeOneCellNamedAfterTheParent()
    {
        var resolved = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]);
        List<FeedGroup> bound =
        [
            Group(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", FeedRole.Payments),
            Group(FeedGroupPolicy.BookingsId, "Feed.ViewBookingsAll", FeedRole.Bookings, FeedGroupPolicy.ViewAll),
            Group(FeedGroupPolicy.BookingsId, "Feed.ViewBookingsQueue", FeedRole.Waitlist, FeedGroupPolicy.ViewQueue),
        ];

        var folded = DefaultActiveFeedStore.FoldSubViews(bound, resolved);

        Assert.Equal([FeedGroupPolicy.PaymentsId, FeedGroupPolicy.BookingsId], folded.Select(g => g.Id));
        var cell = folded[1];
        Assert.Equal("Feed.GroupBookings", cell.LabelKey);
        Assert.Equal(FeedRole.Bookings, cell.Role);
        Assert.Null(cell.ViewId);
        Assert.True(cell.HasSubViews);
        Assert.Equal([FeedGroupPolicy.ViewAll, FeedGroupPolicy.ViewQueue], cell.SubViews!.Select(v => v.ViewId));
    }

    // A sub-view whose guard failed is simply absent; one view left is no axis at all.
    [Fact]
    public void FoldSubViews_OnlyOneViewBound_LeavesACellWithNoAxis()
    {
        var resolved = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]);
        List<FeedGroup> bound =
        [
            Group(FeedGroupPolicy.BookingsId, "Feed.ViewBookingsAll", FeedRole.Bookings, FeedGroupPolicy.ViewAll),
        ];

        var cell = Assert.Single(DefaultActiveFeedStore.FoldSubViews(bound, resolved));

        Assert.False(cell.HasSubViews);
        Assert.Same(cell, cell.ResolveView(FeedGroupPolicy.ViewQueue));
    }

    [Fact]
    public void ResolveView_KnownId_PicksIt_UnknownOrAbsent_FallsBackToTheDefault()
    {
        var all = Group(FeedGroupPolicy.BookingsId, "Feed.ViewBookingsAll", FeedRole.Bookings, FeedGroupPolicy.ViewAll);
        var queue = Group(FeedGroupPolicy.BookingsId, "Feed.ViewBookingsQueue", FeedRole.Waitlist, FeedGroupPolicy.ViewQueue);
        var cell = all with { LabelKey = "Feed.GroupBookings", ViewId = null, SubViews = [all, queue] };

        Assert.Same(queue, cell.ResolveView(FeedGroupPolicy.ViewQueue));
        Assert.Same(all, cell.ResolveView("no-such-view"));
        Assert.Same(all, cell.ResolveView(null));
    }

    private static FeedGroup Group(string id, string labelKey, FeedRole role, string? viewId = null) =>
        new(id, labelKey, AllowsCreate: false, role, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]), ViewId: viewId);
}
