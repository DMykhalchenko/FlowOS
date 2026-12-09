// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Commands;

// #7602 (DEC-329 S6) — the row key «Немає в наявності» / «Є в наявності» of a product. Reversible and idempotent; only the availability changes, never the price, the stock or the name.
public sealed record SetProductAvailabilityCommand(TenantId TenantId, ProductId ProductId, bool IsAvailable);

public sealed class SetProductAvailabilityHandler
{
    private readonly IProductRepository _repository;
    private readonly ShopProductQuota? _quota;

    public SetProductAvailabilityHandler(IProductRepository repository, ShopProductQuota? quota = null)
    {
        _repository = repository;
        _quota = quota;
    }

    public async Task<ProductDto> HandleAsync(SetProductAvailabilityCommand command, CancellationToken cancellationToken)
    {
        var product = await _repository.FindAsync(command.ProductId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("shop.product_not_found");

        if (command.IsAvailable)
        {
            // Putting a product back on sale takes a place on the shelf again, as UpdateProductHandler does; one already on sale never does.
            if (!product.IsAvailable && _quota is not null)
                await _quota.EnsureRoomAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

            product.MarkAvailable();
        }
        else
        {
            product.MarkUnavailable();
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
