using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #3183 — the in-ring «Розблокувати Pro» affordance is the INVERSE of the Pro feature-cell gate: it must
/// appear ONLY for a non-Pro studio (in place of the absent Товари/Замовлення/Досягнення), and NEVER for a
/// Pro one. This resolves the REAL DefaultActiveFeedStore (reusing the Shop gating factory's toggleable
/// entitlement fake) and asserts the cell's presence tracks entitlement — the show-but-gate contract the
/// owner ruled on. GetGroupsAsync only binds loaders, so no DB is queried.
/// </summary>
public sealed class ProUpgradeCellTests(ShopGatingWebFactory factory) : IClassFixture<ShopGatingWebFactory>
{
    private readonly ShopGatingWebFactory _factory = factory;


    private static readonly Guid Tenant = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public async Task NonProStudio_HasTheUnlockProCellInItsRing()
    {
        _factory.Entitlement.IsPro = false;
        var groups = await ResolveHostRingAsync();

        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.ProUpgradeId);
    }

    [Fact]
    public async Task ProStudio_HasNoUnlockProCell_BecauseItHasNothingToUnlock()
    {
        _factory.Entitlement.IsPro = true;
        var groups = await ResolveHostRingAsync();

        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.ProUpgradeId);
    }

    private async Task<IReadOnlyList<FeedGroup>> ResolveHostRingAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IActiveFeedStore>();
        return await store.GetGroupsAsync(
            new PlatformActorId(Guid.NewGuid()), new TenantId(Tenant), [FlowOSRoles.Host]);
    }
}
