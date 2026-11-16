using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain.Identity;

public class PlatformRoleHierarchyTests
{
    [Theory]
    [InlineData(FlowOSRoles.PlatformAdmin, FlowOSRoles.SupportAdmin, true)]
    [InlineData(FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformOperator, true)]
    [InlineData(FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformAdmin, false)]
    [InlineData(FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformOwner, false)]
    [InlineData(FlowOSRoles.PlatformOwner, FlowOSRoles.PlatformAdmin, true)]
    [InlineData(FlowOSRoles.PlatformOwner, FlowOSRoles.PlatformOwner, true)]
    [InlineData(FlowOSRoles.PlatformOperator, FlowOSRoles.SupportAdmin, false)]
    [InlineData(FlowOSRoles.SupportAdmin, FlowOSRoles.SupportAdmin, false)]
    [InlineData(FlowOSRoles.Host, FlowOSRoles.SupportAdmin, false)]
    [InlineData(FlowOSRoles.PlatformOwner, FlowOSRoles.BillingAdmin, false)]
    public void MayManage_FollowsDec138Section4(string actor, string target, bool expected)
        => Assert.Equal(expected, PlatformRoleHierarchy.MayManage(actor, target));

    [Fact]
    public void AtOrAbove_IncludesTheNamedRoleAndEveryHigherOne()
        => Assert.Equal(
            [FlowOSRoles.PlatformOperator, FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformOwner],
            PlatformRoleHierarchy.AtOrAbove(FlowOSRoles.PlatformOperator));

    [Fact]
    public void AtOrAbove_ForAnUnrankedRole_AdmitsNobody()
        => Assert.Empty(PlatformRoleHierarchy.AtOrAbove(FlowOSRoles.BillingAdmin));

    [Fact]
    public void Highest_PicksTheTopRankedRole_AndIgnoresFacetRoles()
        => Assert.Equal(
            FlowOSRoles.PlatformOwner,
            PlatformRoleHierarchy.Highest([FlowOSRoles.Host, FlowOSRoles.PlatformAdmin, FlowOSRoles.PlatformOwner]));

    [Fact]
    public void Highest_OfNoPlatformRole_IsNull()
        => Assert.Null(PlatformRoleHierarchy.Highest([FlowOSRoles.Host]));

    // DEC-319 (#7580): «Юрист» is a right beside the grades — never ranked, given by an owner only.
    [Fact]
    public void TheRightLegal_IsGrantable_ButNotAGrade()
    {
        Assert.True(PlatformRoleHierarchy.IsGrantable(FlowOSRoles.PlatformLegal));
        Assert.False(PlatformRoleHierarchy.IsRanked(FlowOSRoles.PlatformLegal));
        Assert.Null(PlatformRoleHierarchy.Highest([FlowOSRoles.PlatformLegal]));
        Assert.Equal(FlowOSRoles.SupportAdmin, PlatformRoleHierarchy.Highest([FlowOSRoles.SupportAdmin, FlowOSRoles.PlatformLegal]));
    }

    [Theory]
    [InlineData(FlowOSRoles.PlatformOwner, true)]
    [InlineData(FlowOSRoles.PlatformAdmin, false)]
    [InlineData(FlowOSRoles.PlatformOperator, false)]
    [InlineData(FlowOSRoles.SupportAdmin, false)]
    [InlineData(FlowOSRoles.PlatformLegal, false)]
    public void OnlyAnOwner_MayGiveOrTakeTheRightLegal(string actorRole, bool expected) =>
        Assert.Equal(expected, PlatformRoleHierarchy.MayManage(actorRole, FlowOSRoles.PlatformLegal));
}
