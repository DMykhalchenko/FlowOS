// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

public sealed record GetClientQuery(TenantId TenantId, ClientId ClientId);

public sealed class GetClientQueryHandler
{
    private readonly IClientRepository _repository;

    public GetClientQueryHandler(IClientRepository repository) => _repository = repository;

    public async Task<ClientDto?> HandleAsync(GetClientQuery query, CancellationToken cancellationToken)
    {
        var client = await _repository.FindAsync(query.ClientId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return client is null ? null : ClientDto.From(client);
    }
}
