// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record SetLowStockThresholdCommand(TenantId TenantId, ProductId ProductId, int? Threshold);

public sealed class SetLowStockThresholdHandler
{
    private readonly IProductRepository _products;

    public SetLowStockThresholdHandler(IProductRepository products) => _products = products;

    public async Task<ProductDto> HandleAsync(SetLowStockThresholdCommand command, CancellationToken cancellationToken)
    {
        var product = await _products.FindAsync(command.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.product_not_found");

        product.SetLowStockThreshold(command.Threshold);

        await _products.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
