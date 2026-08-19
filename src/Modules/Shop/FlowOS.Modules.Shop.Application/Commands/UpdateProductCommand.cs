// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record UpdateProductCommand(
    TenantId TenantId,
    ProductId ProductId,
    string Name,
    string Category,
    long PriceKopecks,
    int Stock,
    bool IsAvailable);

public sealed class UpdateProductHandler
{
    private readonly IProductRepository _repository;
    public UpdateProductHandler(IProductRepository repository) => _repository = repository;

    public async Task<ProductDto> HandleAsync(UpdateProductCommand command, CancellationToken cancellationToken)
    {
        var product = await _repository.FindAsync(command.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.product_not_found");

        product.UpdateDetails(command.Name, command.Category, command.PriceKopecks, command.Stock, command.IsAvailable);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
