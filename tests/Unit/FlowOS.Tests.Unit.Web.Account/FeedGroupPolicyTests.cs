using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class FeedGroupPolicyTests
{
    [Fact]
    public void Resolve_StudentOnly_YieldsActualDiscoverMyTeachers()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student]);

        // Актуальне stays first so it remains the default active group (§6a); Discover (#1986) then the
        // «Мої вчителі» follow-lens (#2061b) follow it.
        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.MyTeachersId, FeedGroupPolicy.MyStudiosId],
            groups.Select(g => g.Id).ToArray());
        Assert.Equal(FeedRole.Student, groups[0].Role);
        Assert.Equal(FeedRole.Discover, groups[1].Role);
        Assert.Equal(FeedRole.MyTeachers, groups[2].Role);
        Assert.Equal(FeedRole.MyStudios, groups[3].Role);
        Assert.False(groups[3].AllowsCreate);
    }

    [Fact]
    public void Resolve_Teacher_YieldsScheduleWithCreate()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]);

        // Schedule · Spaces (#2322, unclaimed-slots «Простори») · NewStudents · Payments (#2326, «Оплати»).
        Assert.Equal(4, groups.Count);
        Assert.Equal(FeedGroupPolicy.ScheduleId, groups[0].Id);
        Assert.True(groups[0].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.SpacesId, groups[1].Id);
        Assert.False(groups[1].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.NewStudentsId, groups[2].Id);
        Assert.False(groups[2].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.PaymentsId, groups[3].Id);
        Assert.False(groups[3].AllowsCreate);
    }

    [Fact]
    public void Resolve_Host_YieldsStudioWithCreate()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);

        // Studio · Payments (#2326, «Оплати») — both facets can hold Payments.
        Assert.Equal(2, groups.Count);
        Assert.Equal(FeedGroupPolicy.StudioId, groups[0].Id);
        Assert.True(groups[0].AllowsCreate);
        Assert.Equal(FeedGroupPolicy.PaymentsId, groups[1].Id);
        Assert.False(groups[1].AllowsCreate);
    }

    [Fact]
    public void Resolve_TeacherAndHost_YieldsPaymentsOnce()
    {
        // FeedGroupPolicy.Resolve is a pure function callable with any role combination — FeedPage's own
        // ResolveRoles never actually mixes Teacher+Host in one call (roles never mix, #2061/#2072), but
        // this guards the resolver itself: Payments must not be duplicated when both facet roles are
        // present at once (#2326 — a per-facet-block Add would have yielded two "payments" descriptors).
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Single(groups, g => g.Id == FeedGroupPolicy.PaymentsId);
    }

    [Fact]
    public void Resolve_AllFacets_YieldsCanonicalOrder()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Equal(
            [FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.MyTeachersId, FeedGroupPolicy.MyStudiosId, FeedGroupPolicy.ScheduleId, FeedGroupPolicy.SpacesId, FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.StudioId, FeedGroupPolicy.PaymentsId],
            groups.Select(g => g.Id).ToArray());
    }

    [Fact]
    public void Resolve_NoFacetRoles_YieldsEmpty()
    {
        Assert.Empty(FeedGroupPolicy.Resolve([]));
    }
}
