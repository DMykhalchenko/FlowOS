// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// DEC-095/ADR-0019 (#4545) — asks by OWNER. A caller that means the studio says so
// (ConnectionOwner.Studio(tenantId)) rather than having it assumed for them.
public sealed record GetPaymentProviderConnectionQuery(ConnectionOwner Owner, PaymentProvider Provider);

public sealed class GetPaymentProviderConnectionQueryHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    public GetPaymentProviderConnectionQueryHandler(IPaymentProviderConnectionRepository repository) => _repository = repository;

    public async Task<PaymentProviderConnectionDto?> HandleAsync(GetPaymentProviderConnectionQuery query, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(query.Owner, query.Provider, cancellationToken).ConfigureAwait(false);
        return connection is null ? null : PaymentProviderConnectionDto.From(connection);
    }
}
