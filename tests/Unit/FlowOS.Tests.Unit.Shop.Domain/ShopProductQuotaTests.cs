// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Commands;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Shop.Domain;

// D52-X66 / DEC-433 (#12216) — a studio without Pro keeps three products on sale; a fourth, or putting a discontinued one back past three, is refused.
public sealed class ShopProductQuotaTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private sealed class Flags(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on && flag == ReleaseFlags.PlatformProLimits;
    }

    private sealed class Limits(int? limit) : IPlanQuotaQuery
    {
        public Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult(kind == QuotaKind.ShopProducts ? limit : null);
        public Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult<int?>(null);
        public int? NewStudioLimit(QuotaKind kind) => limit;
    }

    private sealed class Products : IProductRepository
    {
        public List<Product> Store { get; } = [];
        public Task<Product?> FindAsync(ProductId id, TenantId tenantId, CancellationToken ct) => Task.FromResult(Store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
        public Task<IReadOnlyList<Product>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => Task.FromResult<IReadOnlyList<Product>>([.. Store.Skip(skip).Take(take)]);
        public Task<IReadOnlyList<Product>> GetAllByTenantAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Product>>([.. Store]);
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(Store.Count(p => p.TenantId == tenantId));
        public Task<int> CountAvailableByTenantAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(Store.Count(p => p.TenantId == tenantId && p.IsAvailable));
        public Task AddAsync(Product product, CancellationToken ct) { Store.Add(product); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private static Products Shelf(int onSale, int discontinued = 0)
    {
        var shelf = new Products();
        for (var i = 0; i < onSale; i++) shelf.Store.Add(Product.Create(Tenant, $"On {i}", "Cat", 1000, 5));
        for (var i = 0; i < discontinued; i++) shelf.Store.Add(Product.Create(Tenant, $"Off {i}", "Cat", 1000, 5, isAvailable: false));
        return shelf;
    }

    private static ShopProductQuota Quota(Products shelf, bool flagOn = true, int? limit = 3) => new(shelf, new Flags(flagOn), new Limits(limit));

    private static Task<ProductDto> Create(Products shelf, ShopProductQuota? quota, bool available = true) =>
        new CreateProductHandler(shelf, quota).HandleAsync(new CreateProductCommand(Tenant, "New", "Cat", 1000, 5, available), CancellationToken.None);

    [Fact]
    public async Task ThirdProduct_IsAllowed_AndFourthIsRefused()
    {
        var shelf = Shelf(2);
        await Create(shelf, Quota(shelf));
        Assert.Equal(3, shelf.Store.Count);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Create(shelf, Quota(shelf)));
        Assert.Equal(DomainErrorCodes.Platform.QuotaExceededShopProducts, ex.Message);
        Assert.Equal(3, shelf.Store.Count);
    }

    [Fact]
    public async Task DiscontinuedProducts_TakeNoPlace()
    {
        var shelf = Shelf(2, discontinued: 5);
        await Create(shelf, Quota(shelf));
        Assert.Equal(8, shelf.Store.Count);
    }

    [Fact]
    public async Task AProductCreatedOffTheShelf_IsNotCounted()
    {
        var shelf = Shelf(3);
        await Create(shelf, Quota(shelf), available: false);
        Assert.Equal(4, shelf.Store.Count);
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsRefused()
    {
        var shelf = Shelf(3);
        await Create(shelf, Quota(shelf, flagOn: false));
        Assert.Equal(4, shelf.Store.Count);
    }

    [Fact]
    public async Task WithNoLimit_NothingIsRefused()
    {
        var shelf = Shelf(7);
        await Create(shelf, Quota(shelf, limit: null));
        Assert.Equal(8, shelf.Store.Count);
    }

    [Fact]
    public async Task APastLimitShelf_IsReadAsReached_AndNothingIsTakenDown()
    {
        var shelf = Shelf(5);
        var reading = await Quota(shelf).ReadAsync(Tenant, CancellationToken.None);
        Assert.True(reading.IsReached);
        Assert.Equal(5, reading.Used);
        Assert.All(shelf.Store, p => Assert.True(p.IsAvailable));
    }

    [Fact]
    public async Task PuttingADiscontinuedProductBack_NeedsAPlace()
    {
        var shelf = Shelf(3, discontinued: 1);
        var off = shelf.Store.First(p => !p.IsAvailable);
        var update = new UpdateProductHandler(shelf, Quota(shelf));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => update.HandleAsync(new UpdateProductCommand(Tenant, off.Id, "Off", "Cat", 1000, 5, true), CancellationToken.None));
        Assert.Equal(DomainErrorCodes.Platform.QuotaExceededShopProducts, ex.Message);
        Assert.False(off.IsAvailable);
    }

    [Fact]
    public async Task SavingAProductAlreadyOnSale_IsNeverRefused()
    {
        var shelf = Shelf(5);
        var on = shelf.Store[0];
        var update = new UpdateProductHandler(shelf, Quota(shelf));

        var dto = await update.HandleAsync(new UpdateProductCommand(Tenant, on.Id, "Renamed", "Cat", 2000, 9, true), CancellationToken.None);
        Assert.Equal("Renamed", dto.Name);
    }

    [Fact]
    public async Task PuttingADiscontinuedProductBack_WithRoom_Works()
    {
        var shelf = Shelf(2, discontinued: 1);
        var off = shelf.Store.First(p => !p.IsAvailable);
        var update = new UpdateProductHandler(shelf, Quota(shelf));

        await update.HandleAsync(new UpdateProductCommand(Tenant, off.Id, "Off", "Cat", 1000, 5, true), CancellationToken.None);
        Assert.True(off.IsAvailable);
    }

    // #7602 — «Є в наявності» of a discontinued product takes a place on the shelf again, as an edit does.
    [Fact]
    public async Task PuttingAProductBackOnSale_PastTheLimit_IsRefused_ButTurningOneOffNever()
    {
        var shelf = Shelf(3, discontinued: 1);
        var handler = new SetProductAvailabilityHandler(shelf, Quota(shelf));
        var off = shelf.Store.First(p => !p.IsAvailable);
        var on = shelf.Store.First(p => p.IsAvailable);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, off.Id, true), CancellationToken.None));
        Assert.Equal(DomainErrorCodes.Platform.QuotaExceededShopProducts, ex.Message);
        Assert.False(off.IsAvailable);

        await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, on.Id, false), CancellationToken.None);
        await handler.HandleAsync(new SetProductAvailabilityCommand(Tenant, off.Id, true), CancellationToken.None);
        Assert.True(off.IsAvailable);
    }
}
