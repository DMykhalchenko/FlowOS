// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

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
    // #12366 — how long past the TTL a charge LiqPay cannot answer for is still held.
    private static readonly TimeSpan UnansweredBound = TimeSpan.FromHours(48);

    private readonly IPaymentRepository _payments;
    private readonly CheckLiqPayChargeHandler _liqPay;
    private readonly ILogger<ExpireStalePaymentsHandler> _logger;

    public ExpireStalePaymentsHandler(IPaymentRepository payments, CheckLiqPayChargeHandler liqPay, ILogger<ExpireStalePaymentsHandler> logger)
    {
        _payments = payments;
        _liqPay = liqPay;
        _logger = logger;
    }

    // #5064 — COMMITTED PER ROW, not once for the whole batch. This sweep is a PRESUMPTION checker
    // ("nobody has settled this in 24h"), never an authority, so a lost race here means an authoritative
    // path (a webhook, the host's manual Accept, the reconcile sweep) genuinely settled the row in the
    // same instant — not an error, and not something to retry within this tick. A single trailing
    // SaveChangesAsync would have rolled back every OTHER legitimately-stale row in the batch along with
    // the one that lost its race; per-row commits confine that to the one row that actually raced.
    public async Task<int> HandleAsync(ExpireStalePaymentsCommand command, CancellationToken cancellationToken)
    {
        var stale = await _payments
            .GetStalePendingAsync(command.Now - command.Ttl, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (stale.Count == 0)
            return 0;

        var expired = 0;
        var asked = 0;

        foreach (var payment in stale)
        {
            // #10905 (audit B, H3) — a refund attempt still Pending after the TTL has an UNKNOWN outcome (the money may already have left), not an abandoned
            // checkout. Expiring it freed the pending-refund slot for a second refund and hid it from the reconcilers, which select Pending only.
            // GetStalePendingAsync no longer returns them; this guards any other implementation and says so.
            if (payment.Kind is SettlementKind.Refund)
            {
                _logger.LogWarning(
                    "Refund attempt {PaymentId} (original {OriginalId}, order {OrderId}, tenant {TenantId}, rail {Provider}) is still Pending after {Age}: its outcome is unknown, left for the refund reconcilers instead of expiring it.",
                    payment.Id, payment.RefundOfPaymentId?.Value, payment.OrderId, payment.TenantId.Value, payment.Provider, command.Now - payment.CreatedAt);
                continue;
            }

            var age = command.Now - payment.CreatedAt;

            // #12366 — the TTL is a presumption; a lost callback of a paid checkout is found here, before the row is given up on.
            if (CheckLiqPayChargeHandler.Applies(payment))
            {
                if (asked++ >= CheckLiqPayChargeHandler.AsksPerRun)
                    continue;

                if (!await _liqPay.MayCloseAsync(payment, age > command.Ttl + UnansweredBound, command.Now, cancellationToken).ConfigureAwait(false))
                    continue;
            }

            payment.Expire(command.Now);

            if (await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
            {
                expired++;

                // #10905 — a later «success after expiry» can only be explained if the expiry itself says which payment, which rail and how long it waited.
                _logger.LogInformation(
                    "Payment {PaymentId} (order {OrderId}, tenant {TenantId}, provider {Provider}, kind {Kind}, ref {ProviderOrderRef}, invoice {InvoiceId}) expired after {Age} Pending (trigger: expiry sweep).",
                    payment.Id, payment.OrderId, payment.TenantId.Value, payment.Provider, payment.Kind, payment.ProviderOrderRef, payment.MonobankInvoiceId?.Value, age);
            }
            else
            {
                // The xmin token didn't match — an authoritative path settled this row between our read
                // and our write. This IS the fix working, not a fault: reloading and expiring again would
                // either no-op (already Expired) or be flatly wrong (now Completed/Failed). Left for the
                // next tick to re-query, which will simply not find it Pending any more.
                _logger.LogInformation(
                    "Payment {PaymentId} (tenant {TenantId}) was settled by another writer while the expiry sweep held it stale; left as settled.",
                    payment.Id, payment.TenantId.Value);
            }
        }

        return expired;
    }
}
