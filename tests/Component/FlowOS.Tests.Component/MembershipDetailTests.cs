using Bunit;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #6726 — MembershipDetail follows the detail-sheet grammar (docs/ui/components/DetailSheet/spec.md): the membership's
// state is the badge row, not the hero's context line; «Діє до» and the visits left are labelled facts.
public sealed class MembershipDetailTests : FlowOSTestContext
{
    public MembershipDetailTests() => Services.AddScoped(_ => Substitute.For<IMembershipAdminClient>());

    private IRenderedComponent<MembershipDetail> RenderDetail(string status, int remaining, bool unlimited = false)
    {
        return Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", status, remaining,
                DateTimeOffset.UtcNow.AddDays(-20), DateTimeOffset.UtcNow.AddDays(10), IsUnlimited: unlimited))
            .Add(c => c.TenantId, Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Active", "ok")]
    [InlineData("Suspended", "wait")]
    [InlineData("Expired", "term")]
    public void Status_IsTheOneBadge_ToneFollowingTheState(string status, string tone)
    {
        var cut = RenderDetail(status, remaining: 3);

        var badge = Assert.Single(cut.FindAll(".mbd-badge"));
        Assert.Contains($"mbd-badge--{tone}", badge.ClassList);
        Assert.Empty(cut.FindAll(".mbd-hero-sub"));
    }

    [Fact]
    public void AnUnknownStatus_DrawsNoBadge_NotTheEnumName()
    {
        var cut = RenderDetail("Frozen", remaining: 3);

        Assert.Empty(cut.FindAll(".mbd-badge"));
        Assert.DoesNotContain("Frozen", cut.Markup);
    }

    // #8655 — nothing stores an Expired status: a membership past its term is Active in the store, so the sheet
    // reads the term (HasLapsed) and shows the «term» badge, with no «visits left» fact and no second badge.
    [Fact]
    public void AnActiveMembershipPastItsTerm_ShowsTheTermBadge_NotActive()
    {
        var cut = Render<MembershipDetail>(p => p
            .Add(c => c.Membership, new TenantMembershipView(
                Guid.NewGuid(), Guid.NewGuid(), "Daria Koval", "8 visits", "Active", 0,
                new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2020, 2, 1, 0, 0, 0, TimeSpan.Zero), HasLapsed: true))
            .Add(c => c.TenantId, Guid.NewGuid()));

        var badge = Assert.Single(cut.FindAll(".mbd-badge"));
        Assert.Contains("mbd-badge--term", badge.ClassList);
        Assert.Single(cut.FindAll(".mbd-row"));
    }

    [Fact]
    public void ASpentMembership_CarriesASecondBadge_AndAnActiveOneWithVisitsDoesNot()
    {
        var spent = RenderDetail("Active", remaining: 0);
        var live = RenderDetail("Active", remaining: 3);

        Assert.Equal(2, spent.FindAll(".mbd-badge").Count);
        Assert.Contains("mbd-badge--wait", spent.FindAll(".mbd-badge")[1].ClassList);
        Assert.Single(live.FindAll(".mbd-badge"));
    }

    [Fact]
    public void VisitsLeft_IsAFact_OnlyWhileActive()
    {
        Assert.Equal(2, RenderDetail("Active", remaining: 3).FindAll(".mbd-row").Count);
        Assert.Single(RenderDetail("Suspended", remaining: 3).FindAll(".mbd-row"));
    }

    // #6736 — an unlimited membership stores 0 visits by construction; it is not spent and never reads «0».
    [Fact]
    public void AnUnlimitedMembership_IsNeverSpent_AndReadsUnlimitedNotZero()
    {
        var cut = RenderDetail("Active", remaining: 0, unlimited: true);

        var badge = Assert.Single(cut.FindAll(".mbd-badge"));
        Assert.Contains("mbd-badge--ok", badge.ClassList);
        var visits = cut.FindAll(".mbd-row")[1];
        Assert.DoesNotContain("0", visits.QuerySelector(".mbd-row-rt")!.TextContent);
        Assert.Equal("Unlimited", visits.QuerySelector(".mbd-row-rt")!.TextContent.Trim());
    }
}
