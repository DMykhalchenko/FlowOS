// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

// Resolve a known set of clients in one round-trip (#2506). Feed cells projecting another module's rows
// hold a ClientId and no name — the owning module cannot join to CRM (a cross-module reference), so the
// Web layer composes the two reads instead (#1904). Ids not found in this tenant are simply absent from
// the result; the caller decides what an unresolvable client looks like.
public sealed record GetClientsByIdsQuery(TenantId TenantId, IReadOnlyCollection<Guid> ClientIds);

public sealed class GetClientsByIdsQueryHandler
{
    private readonly IClientRepository _repository;

    public GetClientsByIdsQueryHandler(IClientRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ClientDto>> HandleAsync(GetClientsByIdsQuery query, CancellationToken cancellationToken)
    {
        var ids = query.ClientIds.Distinct().Select(id => new ClientId(id)).ToList();
        var clients = await _repository.GetByIdsAsync(query.TenantId, ids, cancellationToken).ConfigureAwait(false);
        return clients.Select(ClientDto.From).ToList();
    }
}
