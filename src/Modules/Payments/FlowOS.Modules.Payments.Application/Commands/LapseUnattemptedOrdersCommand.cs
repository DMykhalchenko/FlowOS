// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3988 — announce the orders whose window ran out with no settlement row EVER created against them.
//
// The third sweep in this module, and the only one that does not start from a Payment row. Its siblings
// resolve attempts that happened and went wrong: ExpireStalePaymentsCommand takes Pending past its TTL,
// LapseFailedPaymentsCommand takes Failed past its grace. Both are `.Where(p => ...)` over Payments, so
// neither can see a debt whose checkout was refused BEFORE the row existed — there is no row to be the
// subject of the predicate, and the absence looks exactly like nothing being wrong.
//
// Platform-wide, not tenant-scoped, for the same reason as its siblings: no tenant is in context when a
// timer fires, and a stranded row blocks the tenant that owns it whether or not anyone is logged in. Each
// order is judged against its own state only, so nothing crosses a tenant boundary.
//
// `Ttl` is passed in rather than read here — the domain has no opinion on how long a client may take to
// reach a checkout; the caller configured with the provider windows does.
//
// #3991 — `AnnouncedSubjectPrefixes` is passed in for the same reason and a stronger one: what a subject
// ref MEANS is knowledge this module is not allowed to have (ADR-0004), so the set of kinds anyone is
// listening for arrives from the composition root as opaque strings. See UnattemptedOrderSweepOptions.
public sealed record LapseUnattemptedOrdersCommand(
    DateTimeOffset Now,
    TimeSpan Ttl,
    IReadOnlyList<string> AnnouncedSubjectPrefixes,
    int BatchSize = 200);

public sealed class LapseUnattemptedOrdersHandler
{
    private readonly IOrderRepository _orders;

    public LapseUnattemptedOrdersHandler(IOrderRepository orders) => _orders = orders;

    public async Task<int> HandleAsync(LapseUnattemptedOrdersCommand command, CancellationToken cancellationToken)
    {
        // #3991 — refuses rather than sweeping nothing. An empty list would make every tick return zero
        // and log nothing, which is exactly what a healthy platform looks like: the sweep would be off and
        // no one would learn it for months. UnattemptedOrderSweepOptions catches this at startup; this
        // catches a command constructed without going through it, which every caller in the tests is.
        //
        // BOTH refusals, not just the empty one: a blank entry is a prefix of every string, so it restores
        // the platform-wide sweep this scoping exists to end — and unlike an empty list it reads as
        // configured. Guarding one and not the other would leave the worse half open.
        if (command.AnnouncedSubjectPrefixes.Count == 0)
            throw new InvalidOperationException("payments.unattempted_sweep_unconfigured");

        if (command.AnnouncedSubjectPrefixes.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("payments.unattempted_sweep_prefix_blank");

        var unattempted = await _orders
            .GetUnattemptedAsync(
                command.Now - command.Ttl,
                command.AnnouncedSubjectPrefixes,
                command.BatchSize,
                cancellationToken)
            .ConfigureAwait(false);

        if (unattempted.Count == 0)
            return 0;

        foreach (var order in unattempted)
            order.LapseWithoutAttempt(command.Now);

        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return unattempted.Count;
    }
}
