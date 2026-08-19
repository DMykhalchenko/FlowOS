// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3417 — resolve the Pending payments whose in-flight window has run out.
//
// Platform-wide, not tenant-scoped: there is no tenant in context when a timer fires, and a stranded row
// blocks the tenant that owns it whether or not anyone from that tenant is logged in. Each row is expired
// against its own state only, so nothing crosses a tenant boundary (see IPaymentRepository.GetStalePendingAsync).
//
// `Ttl` is passed in rather than read here: the domain has no opinion on how long a checkout may take, the
// providers do, and the caller is the one configured with their windows.
public sealed record ExpireStalePaymentsCommand(DateTimeOffset Now, TimeSpan Ttl, int BatchSize = 200);

public sealed class ExpireStalePaymentsHandler
{
    private readonly IPaymentRepository _payments;

    public ExpireStalePaymentsHandler(IPaymentRepository payments) => _payments = payments;

    public async Task<int> HandleAsync(ExpireStalePaymentsCommand command, CancellationToken cancellationToken)
    {
        var stale = await _payments
            .GetStalePendingAsync(command.Now - command.Ttl, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (stale.Count == 0)
            return 0;

        foreach (var payment in stale)
            payment.Expire(command.Now);

        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return stale.Count;
    }
}
