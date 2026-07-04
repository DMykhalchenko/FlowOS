using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class FeedGroupPolicyTests
{
    [Fact]
    public void Resolve_StudentOnly_YieldsActualThenDiscover()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student]);

        // Актуальне must stay first so it remains the default active group (§6a); Discover follows it (#1986).
        Assert.Equal([FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId], groups.Select(g => g.Id).ToArray());
        Assert.Equal(FeedRole.Student, groups[0].Role);
        Assert.Equal(FeedRole.Discover, groups[1].Role);
        Assert.False(groups[1].AllowsCreate);
    }

    [Fact]
    public void Resolve_Teacher_YieldsScheduleWithCreate()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]);

        Assert.Equal(2, groups.Count);
        Assert.Equal(FeedGroupPolicy.ScheduleId, groups[0].Id);
        Assert.True(groups[0].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.NewStudentsId, groups[1].Id);
        Assert.False(groups[1].AllowsCreate);
    }

    [Fact]
    public void Resolve_Host_YieldsStudioWithCreate()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);

        Assert.Single(groups);
        Assert.Equal(FeedGroupPolicy.StudioId, groups[0].Id);
        Assert.True(groups[0].AllowsCreate);
    }

    [Fact]
    public void Resolve_AllFacets_YieldsCanonicalOrder()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.ScheduleId, FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.StudioId],
            groups.Select(g => g.Id).ToArray());
    }

    [Fact]
    public void Resolve_NoFacetRoles_YieldsEmpty()
    {
        Assert.Empty(FeedGroupPolicy.Resolve([]));
    }
}
