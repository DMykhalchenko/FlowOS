using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Web.Components;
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
        // Save now lives in the contextual dock (#1414) — the form has no inline button; submitting the
        // EditForm runs the same OnValidSubmit the dock's Save fires.
        cut.Find("form").Submit();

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
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal("Yoga Mat", _shopClient.CreatedName);
            Assert.False(_shopClient.CreatedIsAvailable);
        });
    }

    // #2857 — the create form must expose a photo-upload control. The whole image backend
    // (SetProductImageCommand/Handler, the endpoint, ProductDto.ImageRef) existed and was tested, but no
    // UI reached it — an unreachable door. This asserts the door is now rendered: FlowUpload emits a
    // file input (.fu-input), and the block leads the form with a placeholder until a file is picked.
    [Fact]
    public void Create_RendersPhotoUploadControl()
    {
        var cut = RenderCreateProductPage(Guid.NewGuid());

        Assert.NotNull(cut.Find("input.fu-input"));
        Assert.NotNull(cut.Find(".cp-photo-placeholder"));
    }

    // #2857 — edit mode prefills the preview from the product's existing image, served at /media/{ref}.
    [Fact]
    public void Edit_WithImage_PrefillsPhotoPreview()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _shopClient.ProductForEdit = new ProductDto(id, "Yoga Mat", "Equipment", 50000, 7, true, "prod-key");

        var cut = RenderEditProductPage(tenantId, id);

        cut.WaitForAssertion(() =>
            Assert.Equal("/media/prod-key", cut.Find("img.cp-photo-preview").GetAttribute("src")));
    }

    // ── Edit mode (#1414) ────────────────────────────────────────────────

    [Fact]
    public void Edit_PreFills_Fields_FromLoadedProduct()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _shopClient.ProductForEdit = new ProductDto(id, "Yoga Mat", "Equipment", 50000, 7, true, null);

        var cut = RenderEditProductPage(tenantId, id);

        cut.WaitForAssertion(() =>
            Assert.Equal("Yoga Mat", cut.Find("input[name=product-name]").GetAttribute("value")));
        Assert.Equal("Equipment", cut.Find("input[name=product-category]").GetAttribute("value"));
        Assert.Equal("500", cut.Find("input[name=product-price]").GetAttribute("value"));
        Assert.Equal("7", cut.Find("input[name=product-stock]").GetAttribute("value"));
    }

    [Fact]
    public void Edit_Save_Calls_UpdateProduct_WithEditedFields()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _shopClient.ProductForEdit = new ProductDto(id, "Yoga Mat", "Equipment", 50000, 7, true, null);

        var cut = RenderEditProductPage(tenantId, id);
        cut.WaitForAssertion(() =>
            Assert.Equal("Yoga Mat", cut.Find("input[name=product-name]").GetAttribute("value")));

        cut.Find("input[name=product-name]").Change("Premium Mat");
        cut.Find("input[name=product-price]").Change("750");
        cut.Find("input[name=product-stock]").Change("3");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_shopClient.UpdateCalled);
            Assert.False(_shopClient.CreateCalled);
            Assert.Equal(id, _shopClient.LastUpdateProductId);
            Assert.Equal("Premium Mat", _shopClient.LastUpdateName);
            Assert.Equal(75000, _shopClient.LastUpdatePriceKopecks);
            Assert.Equal(3, _shopClient.LastUpdateStock);
        });
    }

    // #10732 (audit class К5) — a failed read of the product is an error with a retry, never the empty form; the retry fills the form once the read works.
    [Fact]
    public void Edit_WhenTheReadFails_ShowsAnErrorWithARetry_AndNoEmptyForm_ThenTheRetryFillsTheForm()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _shopClient.ProductForEdit = new ProductDto(id, "Yoga Mat", "Equipment", 50000, 7, true, null);
        _shopClient.FailingEditReads = 1;

        var cut = RenderEditProductPage(tenantId, id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=alert]")));
        Assert.Empty(cut.FindAll("input[name=product-name]"));
        Assert.False(cut.FindComponent<FlowOS.Web.Components.Shared.FlowCreatePanel>().Instance.CanSave);

        cut.Find("[role=alert] button").Click();

        cut.WaitForAssertion(() => Assert.Equal("Yoga Mat", cut.Find("input[name=product-name]").GetAttribute("value")));
    }

    [Fact]
    public async Task Edit_DeleteKey_Confirm_Calls_DiscontinueProduct()
    {
        var tenantId = Guid.NewGuid();
        var id = Guid.NewGuid();
        _shopClient.ProductForEdit = new ProductDto(id, "Yoga Mat", "Equipment", 50000, 7, true, null);

        var cut = RenderEditProductPage(tenantId, id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        var danger = dock.Current!.Keys!.First(k => k.Kind == DockKeyKind.Danger);
        await cut.InvokeAsync(() => danger.OnClick.InvokeAsync());

        Assert.False(_shopClient.DiscontinueCalled);   // first press only opens the confirm

        cut.FindAll("button").First(b => b.TextContent.Contains("Remove from catalogue", StringComparison.OrdinalIgnoreCase)).Click();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_shopClient.DiscontinueCalled);
            Assert.Equal(id, _shopClient.LastDiscontinueProductId);
        });
    }

    // #3181 — Shop is a Pro capability: a non-Pro studio reaching the create form by URL is redirected to the
    // feed home (#2230; the interim gate before #3183's paywall UX), and the form never renders. The endpoint
    // filter is the real security boundary; this proves the route door is shut too.
    [Fact]
    public void Create_ForANonProStudio_RedirectsToFeedHome_AndDoesNotRenderTheForm()
    {
        _shopClient.IsPro = false;
        var tenantId = Guid.NewGuid();

        var cut = RenderCreateProductPage(tenantId);

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.WaitForAssertion(() => Assert.EndsWith("/me/feed", nav.Uri));
        Assert.Empty(cut.FindAll("input[name=product-name]"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderCreateProductPage(Guid tenantId)
    {
        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateProductPage>());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditProductPage(Guid tenantId, Guid productId)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/shop/products/{productId}/edit");

        var authState = Task.FromResult(new AuthenticationState(BuildUser(tenantId)));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateProductPage>(child => child.Add(p => p.ProductId, productId)));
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
        // #3181 — the form pages redirect a non-Pro studio out. Default Pro so the existing form tests
        // exercise the create/edit surface; the redirect test flips it to false.
        public bool IsPro { get; set; } = true;
        public Task<bool> IsProAsync(TenantId tenantId, CancellationToken cancellationToken) => Task.FromResult(IsPro);

        public Guid? LastTenantId { get; private set; }
        public string CreatedName { get; private set; } = string.Empty;
        public bool CreatedIsAvailable { get; private set; }
        public bool CreateCalled { get; private set; }

        public ProductDto? ProductForEdit { get; set; }
        public bool UpdateCalled { get; private set; }
        public Guid? LastUpdateProductId { get; private set; }
        public string LastUpdateName { get; private set; } = string.Empty;
        public long LastUpdatePriceKopecks { get; private set; }
        public int LastUpdateStock { get; private set; }
        public bool DiscontinueCalled { get; private set; }
        public Guid? LastDiscontinueProductId { get; private set; }

        public Task<ProductDto> CreateProductAsync(TenantId tenantId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            CreatedName = name;
            CreatedIsAvailable = isAvailable;
            CreateCalled = true;
            return Task.FromResult(new ProductDto(Guid.NewGuid(), name, category, priceKopecks, stock, isAvailable, null));
        }

        public bool SetImageCalled { get; private set; }
        public Guid? LastSetImageProductId { get; private set; }

        public Task<ProductDto> SetProductImageAsync(TenantId tenantId, Guid productId, string contentType, Stream stream, CancellationToken cancellationToken)
        {
            SetImageCalled = true;
            LastSetImageProductId = productId;
            return Task.FromResult(new ProductDto(productId, "X", "Y", 100, 1, true, "img-key"));
        }

        // #10732 — the first N reads fail, so a page's error state and its retry can be tested.
        public int FailingEditReads { get; set; }

        public Task<ProductDto?> GetProductForEditAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        {
            if (FailingEditReads > 0)
            {
                FailingEditReads--;
                throw new InvalidOperationException("read failed");
            }

            return Task.FromResult(ProductForEdit);
        }

        public Task<ProductDto> UpdateProductAsync(TenantId tenantId, Guid productId, string name, string category, long priceKopecks, int stock, bool isAvailable, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            UpdateCalled = true;
            LastUpdateProductId = productId;
            LastUpdateName = name;
            LastUpdatePriceKopecks = priceKopecks;
            LastUpdateStock = stock;
            return Task.FromResult(new ProductDto(productId, name, category, priceKopecks, stock, isAvailable, null));
        }

        public Task<ProductDto> DiscontinueProductAsync(TenantId tenantId, Guid productId, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId.Value;
            DiscontinueCalled = true;
            LastDiscontinueProductId = productId;
            var p = ProductForEdit ?? new ProductDto(productId, "X", "Y", 100, 1, false, null);
            return Task.FromResult(p with { IsAvailable = false });
        }

        public Task<IReadOnlyList<ProductDto>> GetAllProductsAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<ProductDto>>([]);


        public Task<IReadOnlyList<TenantOrderView>> GetOrdersInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<TenantOrderView>>([]);



        public Task<PagedResult<ProductDto>> GetProductsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ProductDto>([], 0, page, pageSize));

        public Task<PagedResult<OrderDto>> GetOrdersAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<OrderDto>([], 0, page, pageSize));

        public Task<OrderDto> PlaceOrderAsync(TenantId tenantId, Guid clientId, IReadOnlyList<OrderItemRequest> items, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<OrderDto> CancelOrderAsync(TenantId tenantId, Guid orderId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<OrderDto> IssueOrderAsync(TenantId tenantId, Guid orderId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductDto> SetLowStockThresholdAsync(TenantId tenantId, Guid productId, int? threshold, CancellationToken ct) => throw new NotSupportedException();
    }
}
