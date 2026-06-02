using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Shop.Application.Queries;

public sealed record GetTenantProductsQuery(TenantId TenantId);

public sealed class GetTenantProductsQueryHandler
{
    private readonly IProductRepository _repository;
    public GetTenantProductsQueryHandler(IProductRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ProductDto>> HandleAsync(GetTenantProductsQuery query, CancellationToken cancellationToken)
    {
        var products = await _repository.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        return products.Select(ProductDto.From).ToList();
    }
}
