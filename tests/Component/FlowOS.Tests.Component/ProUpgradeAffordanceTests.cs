using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using FlowOS.Web.Components.Shared;
using Microsoft.Extensions.Configuration;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #3183 — the in-ring «Розблокувати Pro» show-but-gate affordance. These cover the two PURE pieces: the
// descriptor is resolved for a studio, and its always-empty cell maps to the single upgrade card. The
// entitlement-conditioned PRESENCE (only for a non-Pro studio) is proven against the real store in
// ProUpgradeCellTests (Integration.Web), because that is where IProEntitlementQuery is wired.
public sealed class ProUpgradeAffordanceTests
{
    [Fact]
    public void Resolve_ForAHost_IncludesTheProUpgradeDescriptor()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);

        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.ProUpgradeId && g.Role == FeedRole.ProUpgrade);
    }

    [Fact]
    public void Resolve_ForAStudentOnly_HasNoProUpgradeDescriptor()
    {
        // The upgrade affordance is a studio (tenant) concern — a plain student's ring never carries it.
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student]);

        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.ProUpgradeId);
    }

    [Fact]
    public void Assist_ForTheProUpgradeCell_IsTheUpgradeCard_RoutingToPlanComparison()
    {
        var provider = new RoleBasedFeedAssistProvider();

        var assist = provider.GetAssist(FeedRole.ProUpgrade, FeedGroupPolicy.ProUpgradeId, FeedAssistContext.Empty);

        Assert.NotNull(assist);
        var card = Assert.Single(assist!.Cards);
        Assert.Equal("/admin/settings/billing/plans", card.NavigateTo);
        Assert.Equal("FeedAssist.ProUpgrade.Title", card.TitleKey);
    }

    [Fact]
    public void ProUpgradeCell_IsTimeless_SoItGetsNoDayMarkers()
    {
        // Its loader is always empty and it has no clock; a day divider would impose an axis it lacks.
        // Rows that WOULD satisfy the density term (#5944) are passed deliberately, so this asserts the
        // Timeless rule and not the new gate: an empty list would make it pass for the wrong reason.
        var now = DateTimeOffset.UtcNow;
        IFeedItem[] dense = [new StubRow(now), new StubRow(now.AddHours(-1))];

        Assert.False(FeedDayMarkerRule.ShouldMarkDays(
            FeedRole.ProUpgrade, now.AddDays(-30), now, dense, new StudioTime(new ConfigurationBuilder().Build())));
    }

    private sealed record StubRow(DateTimeOffset When) : IFeedItem
    {
        Guid IFeedItem.Id => Guid.Empty;
        string IFeedItem.Title => string.Empty;
        DateTimeOffset IFeedItem.FeedTime => When;
        string? IFeedItem.AccentElement => null;
        bool IFeedItem.HasTime => true;
        FeedItemKind IFeedItem.Kind => FeedItemKind.Other;
    }
}
