// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IPaymentProviderConnectionRepository
{
    // DEC-095/ADR-0019 (#4545) — keyed by OWNER, not tenant. The predicate is what isolates these rows
    // (there has never been a global query filter on this entity), so it is the predicate that had to
    // change; the enforcement model did not.
    Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken);
    Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken cancellationToken);
    Task AddAsync(PaymentProviderConnection connection, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
