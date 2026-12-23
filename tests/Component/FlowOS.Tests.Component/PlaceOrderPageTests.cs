// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.CRM;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Shop;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #10737 (audit class К8, layer 2) — «Оформити замовлення» keeps its action in the dock of FlowCreatePanel, not in a button of its own.
public sealed class PlaceOrderPageTests : FlowOSTestContext
{
    [Fact]
    public void ThePlaceOrderAction_LivesInTheDock_NotInTheForm()
    {
        var shop = Substitute.For<IShopAdminClient>();
        shop.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        shop.GetProductsAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ProductDto>([], 0, 1, 50));
        Services.AddSingleton(shop);
        var crm = Substitute.For<ICrmAdminClient>();
        crm.SearchClientsAsync(Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ClientDto>([], 0, 1, 10));
        Services.AddSingleton(crm);
        var dock = Services.GetRequiredService<ShellDockState>();

        var cut = RenderPage(Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.True(dock.ContextActive));
        Assert.Empty(cut.FindAll(".flow-form-actions"));
        Assert.Equal("Place order", dock.Current!.SaveLabel);
        Assert.Equal(DockKeyKind.Primary, dock.Current.Keys![^1].Kind);
    }

    [Fact]
    public async Task ThePlaceOrderKey_WithNoClientAndNoProduct_ShowsBothMissingAndPlacesNothing()
    {
        var shop = Substitute.For<IShopAdminClient>();
        shop.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        shop.GetProductsAsync(Arg.Any<TenantId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ProductDto>([], 0, 1, 50));
        Services.AddSingleton(shop);
        var crm = Substitute.For<ICrmAdminClient>();
        crm.SearchClientsAsync(Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(new PagedResult<ClientDto>([], 0, 1, 10));
        Services.AddSingleton(crm);
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = RenderPage(Guid.NewGuid());
        cut.WaitForAssertion(() => Assert.True(dock.ContextActive));

        Assert.True(dock.Current!.Keys![^1].Enabled);
        await cut.InvokeAsync(() => dock.Current.OnSave.InvokeAsync());

        Assert.Single(cut.FindAll("#po-client-err"));
        Assert.Single(cut.FindAll("#po-items-err"));
        Assert.Single(cut.FindAll("[data-testid=form-summary]"));
        await shop.DidNotReceiveWithAnyArgs().PlaceOrderAsync(default, default, default!, default);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Receptionist"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"))));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<PlaceOrderPage>());
    }
}
