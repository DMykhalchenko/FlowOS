using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components.Pages.Admin.Shop;
using FlowOS.Web.Shop;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateProductPageTests : FlowOSTestContext
{
    private readonly FakeShopAdminClient _shopClient = new();

    public CreateProductPageTests()
    {
        Services.AddSingleton<IShopAdminClient>(_shopClient);
    }

    [Fact]
    public void Create_DefaultsToAvailable_OnSale()
    {
        var tenantId = Guid.NewGuid();
        var cut = RenderCreateProductPage(tenantId);

        cut.Find("input[name=product-name]").Change("Yoga Mat");
        cut.Find("input[name=product-category]").Change("Equipment");
        cut.Find("input[name=product-price]").Change("500");
        cut.Find("input[name=product-stock]").Change("10");
        cut.Find("button[type=submit]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Yoga Mat", _shopClient.CreatedName);
            Assert.Equal(tenantId, _shopClient.LastTenantId);
            Assert.True(_shopClient.CreatedIsAvailable);
        });
    }

    [Fact]
    public void Create_HiddenStatus_CreatesUnavailableProduct()
    {
        var tenantId = Guid.NewGuid();
        var cut = RenderCreateProductPage(tenantId);

        cut.Find("input[name=product-name]").Change("Yoga Mat");
        cut.Find("input[name=product-category]").Change("Equipment");
        cut.Find("input[name=product-price]").Change("500");
        cut.Find("input[name=product-stock]").Change("10");

        // Flip the «Статус» segmented toggle to «Прихований» — the second option.
        cut.FindAll("button").First(b => b.TextContent.Contains("Hidden", StringComparison.OrdinalIgnoreCase)).Click();
        cut.Find("button[type=submit]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Yoga Mat", _shopClient.CreatedName);
            Assert.False(_shopClient.CreatedIsAvailable);
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCreateProductPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateProductPage>());
    }

    private static ClaimsPrincipal BuildUser(Guid tenantId) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Receptionist"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));

    private sealed class FakeShopAdminClient : IShopAdminClient
    {
        public Guid? LastTenantId { get; private set; }
        public string CreatedName { get; private set; } = string.Empty;
        public bool CreatedIsAvailable { get; private set; }

        public Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            CreatedName = name;
            CreatedIsAvailable = isAvailable;
            return Task.FromResult(new ProductDto(Guid.NewGuid(), name, category, priceKopecks, stock, isAvailable, null));
        }

        public Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ProductDto>([], 0, page, pageSize));

        public Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<OrderDto>([], 0, page, pageSize));

        public Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
