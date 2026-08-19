// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.CRM.Application.Queries;

// The read behind the «Клієнти» feed cell (#2540, epic #2473) — every client whose relationship with the
// studio BEGAN in [From, To].
//
// This query could not have been written before #2542. A client carried no time of any kind: Id, names,
// contacts, status, note, GDPR flags — and the only timestamp on the aggregate was a CONSENT date, which
// is about a permission, not about a relationship. So the platform whose whole subject is EARNED
// RELATIONSHIPS could not say when one had begun, the roster had no axis to project onto, and «new
// student» had to be inferred from other modules' events rather than read off the client itself.
//
// `RelationshipStartedAt` is that axis, and it is what turns the roster from a screen you interrogate into
// a feed you read: not "type a name and I will tell you if they exist", but "here is who joined, and when".
public sealed record GetTenantClientsInWindowQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetTenantClientsInWindowQueryHandler
{
    private readonly IClientRepository _repository;

    public GetTenantClientsInWindowQueryHandler(IClientRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<ClientDto>> HandleAsync(
        GetTenantClientsInWindowQuery query, CancellationToken cancellationToken)
    {
        var clients = await _repository
            .GetJoinedInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        return clients.Select(ClientDto.From).ToList();
    }
}
