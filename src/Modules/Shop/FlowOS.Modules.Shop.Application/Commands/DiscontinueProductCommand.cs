// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

// Retire a product from the catalogue (#1414) — the edit surface's danger key «Прибрати товар».
// Idempotent: Discontinue only flips IsAvailable, so re-running is harmless.
public sealed record DiscontinueProductCommand(TenantId TenantId, ProductId ProductId);

public sealed class DiscontinueProductHandler
{
    private readonly IProductRepository _repository;
    public DiscontinueProductHandler(IProductRepository repository) => _repository = repository;

    public async Task<ProductDto> HandleAsync(DiscontinueProductCommand command, CancellationToken cancellationToken)
    {
        var product = await _repository.FindAsync(command.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.product_not_found");

        product.Discontinue();

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
