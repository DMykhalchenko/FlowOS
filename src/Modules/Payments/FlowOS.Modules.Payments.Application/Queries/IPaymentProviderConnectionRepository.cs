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

    // AUD-PAYM-028 (#9069) — the row carries a row version, and the «verified» stamp is written on every payment callback of a
    // studio, so two callbacks that arrive together stamp the same row. The stamp is a fact about the credential, independent
    // of the payment, and nobody should lose a payment over it: the loser of that race is told `false`, its stamp is dropped and
    // nothing it had pending on the connection survives to fail a later save. The default saves as before, for a store with no row version.
    async Task<bool> TrySaveVerificationStampAsync(CancellationToken cancellationToken)
    {
        await SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
