// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record SetProductImageCommand(TenantId TenantId, ProductId ProductId, MediaRef Image);

public sealed class SetProductImageHandler
{
    private readonly IProductRepository _repository;
    public SetProductImageHandler(IProductRepository repository) => _repository = repository;

    public async Task<ProductDto> HandleAsync(SetProductImageCommand command, CancellationToken cancellationToken)
    {
        var product = await _repository.FindAsync(command.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.product_not_found");

        product.SetImage(command.Image);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
