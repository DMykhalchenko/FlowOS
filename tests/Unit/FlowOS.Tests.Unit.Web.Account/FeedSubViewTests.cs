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
        var resolved = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]);
        List<FeedGroup> bound =
        [
            Group(FeedGroupPolicy.PaymentsId, "Feed.GroupPayments", FeedRole.Payments),
            Group(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipsIssued", FeedRole.Memberships, FeedGroupPolicy.ViewIssued),
            Group(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipPlans", FeedRole.MembershipPlans, FeedGroupPolicy.ViewPlans),
        ];

        var folded = DefaultActiveFeedStore.FoldSubViews(bound, resolved);

        Assert.Equal([FeedGroupPolicy.PaymentsId, FeedGroupPolicy.MembershipsId], folded.Select(g => g.Id));
        var cell = folded[1];
        Assert.Equal("Feed.GroupMemberships", cell.LabelKey);
        Assert.Equal(FeedRole.Memberships, cell.Role);
        Assert.Null(cell.ViewId);
        Assert.True(cell.HasSubViews);
        Assert.Equal([FeedGroupPolicy.ViewIssued, FeedGroupPolicy.ViewPlans], cell.SubViews!.Select(v => v.ViewId));
    }

    // A sub-view whose guard failed is simply absent; one view left is no axis at all.
    [Fact]
    public void FoldSubViews_OnlyOneViewBound_LeavesACellWithNoAxis()
    {
        var resolved = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]);
        List<FeedGroup> bound =
        [
            Group(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipsIssued", FeedRole.Memberships, FeedGroupPolicy.ViewIssued),
        ];

        var cell = Assert.Single(DefaultActiveFeedStore.FoldSubViews(bound, resolved));

        Assert.False(cell.HasSubViews);
        Assert.Same(cell, cell.ResolveView(FeedGroupPolicy.ViewPlans));
    }

    [Fact]
    public void ResolveView_KnownId_PicksIt_UnknownOrAbsent_FallsBackToTheDefault()
    {
        var issued = Group(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipsIssued", FeedRole.Memberships, FeedGroupPolicy.ViewIssued);
        var plans = Group(FeedGroupPolicy.MembershipsId, "Feed.ViewMembershipPlans", FeedRole.MembershipPlans, FeedGroupPolicy.ViewPlans);
        var cell = issued with { LabelKey = "Feed.GroupMemberships", ViewId = null, SubViews = [issued, plans] };

        Assert.Same(plans, cell.ResolveView(FeedGroupPolicy.ViewPlans));
        Assert.Same(issued, cell.ResolveView("no-such-view"));
        Assert.Same(issued, cell.ResolveView(null));
    }

    private static FeedGroup Group(string id, string labelKey, FeedRole role, string? viewId = null) =>
        new(id, labelKey, AllowsCreate: false, role, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]), ViewId: viewId);
}
