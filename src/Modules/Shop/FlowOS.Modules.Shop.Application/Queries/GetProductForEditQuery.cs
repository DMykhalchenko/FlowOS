// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Queries;

// Tenant-scoped load of one product's editable fields (#1414) for the admin edit form. Returns null
// when the product does not exist in the tenant — the edit page then shows a not-found state. The
// full ProductDto already carries every editable field, so no separate edit DTO is needed.
public sealed record GetProductForEditQuery(TenantId TenantId, ProductId ProductId);

public sealed class GetProductForEditHandler
{
    private readonly IProductRepository _repository;
    public GetProductForEditHandler(IProductRepository repository) => _repository = repository;

    public async Task<ProductDto?> HandleAsync(GetProductForEditQuery query, CancellationToken cancellationToken)
    {
        var product = await _repository.FindAsync(query.ProductId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return product is null ? null : ProductDto.From(product);
    }
}
