// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Application.Queries;
using FlowOS.Modules.Shop.Application.Quotas;
using FlowOS.Modules.Shop.Domain.Aggregates;

namespace FlowOS.Modules.Shop.Application.Commands;

public sealed record CreateProductCommand(TenantId TenantId, string Name, string Category, long PriceKopecks, int Stock, bool IsAvailable = true);

public sealed class CreateProductHandler
{
    private readonly IProductRepository _repository;
    private readonly ShopProductQuota? _quota;

    public CreateProductHandler(IProductRepository repository, ShopProductQuota? quota = null)
    {
        _repository = repository;
        _quota = quota;
    }

    public async Task<ProductDto> HandleAsync(CreateProductCommand command, CancellationToken cancellationToken)
    {
        if (command.IsAvailable && _quota is not null)
            await _quota.EnsureRoomAsync(command.TenantId, cancellationToken).ConfigureAwait(false);

        var product = Product.Create(command.TenantId, command.Name, command.Category, command.PriceKopecks, command.Stock, command.IsAvailable);
        await _repository.AddAsync(product, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ProductDto.From(product);
    }
}
