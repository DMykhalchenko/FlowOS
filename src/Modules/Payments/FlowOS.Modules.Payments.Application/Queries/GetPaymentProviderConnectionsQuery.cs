// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// DEC-095/ADR-0019 (#4545) — asks by OWNER. A caller that means the studio says so
// (ConnectionOwner.Studio(tenantId)) rather than having it assumed for them.
public sealed record GetPaymentProviderConnectionsQuery(ConnectionOwner Owner);

public sealed class GetPaymentProviderConnectionsQueryHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public GetPaymentProviderConnectionsQueryHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PaymentProviderConnectionDto>> HandleAsync(GetPaymentProviderConnectionsQuery query, CancellationToken cancellationToken)
    {
        var connections = await _repository.GetByOwnerAsync(query.Owner, cancellationToken).ConfigureAwait(false);
        return connections.Select(PaymentProviderConnectionDto.From).ToList();
    }
}
