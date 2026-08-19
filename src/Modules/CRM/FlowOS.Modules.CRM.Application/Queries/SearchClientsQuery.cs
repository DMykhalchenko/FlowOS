// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.CRM.Application.Queries;

public sealed record SearchClientsQuery(TenantId TenantId, string? SearchTerm, PageRequest Page);

public sealed class SearchClientsQueryHandler
{
    private readonly IClientRepository _repository;

    public SearchClientsQueryHandler(IClientRepository repository) => _repository = repository;

    public async Task<PagedResult<ClientDto>> HandleAsync(SearchClientsQuery query, CancellationToken cancellationToken)
    {
        var total = await _repository.CountAsync(query.TenantId, query.SearchTerm, cancellationToken).ConfigureAwait(false);
        var clients = await _repository.SearchAsync(query.TenantId, query.SearchTerm, query.Page.Skip, query.Page.PageSize, cancellationToken).ConfigureAwait(false);
        return PagedResult<ClientDto>.From(clients.Select(ClientDto.From).ToList(), total, query.Page);
    }
}
