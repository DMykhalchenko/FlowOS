// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record ClearProductImageCommand(TenantId TenantId, ProductId ProductId);

public sealed class ClearProductImageHandler
{
    private readonly IProductRepository _repository;
    public ClearProductImageHandler(IProductRepository repository) => _repository = repository;

    public async Task<ProductDto> HandleAsync(ClearProductImageCommand command, CancellationToken cancellationToken)
    {
        var product = await _repository.FindAsync(command.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.product_not_found");

        product.ClearImage();
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
