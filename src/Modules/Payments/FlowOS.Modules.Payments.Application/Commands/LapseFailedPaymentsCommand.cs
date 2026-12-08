// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #3832 / owner ruling on #3845 — the grace half of a refusal.
//
// A declined card ends the ATTEMPT, not necessarily the intent: the client is at the checkout and usually
// reaches for another card. So the refusal starts a clock, and this sweep is the clock running out. It is
// the sibling of ExpireStalePaymentsCommand — that one resolves a checkout nobody ever came back to, this
// one resolves a checkout that came back refused and was then left alone.
//
// `Grace` is passed in for the same reason ExpireStalePaymentsCommand's `Ttl` is: the domain has no opinion
// on how long a client should get to find a second card, and the caller is the one that is configured.
public sealed record LapseFailedPaymentsCommand(DateTimeOffset Now, TimeSpan Grace, int BatchSize = 200);

public sealed class LapseFailedPaymentsHandler
{
    // #12366 — how long past the grace a refusal LiqPay cannot answer for is still held.
    private static readonly TimeSpan UnansweredBound = TimeSpan.FromHours(24);

    private readonly IPaymentRepository _payments;
    private readonly CheckLiqPayChargeHandler _liqPay;
    private readonly ReconcileMonobankInvoicesHandler _monobank;
    private readonly ILogger<LapseFailedPaymentsHandler> _logger;

    public LapseFailedPaymentsHandler(IPaymentRepository payments, ReconcileMonobankInvoicesHandler monobank, CheckLiqPayChargeHandler liqPay, ILogger<LapseFailedPaymentsHandler> logger)
    {
        _payments = payments;
        _liqPay = liqPay;
        _monobank = monobank;
        _logger = logger;
    }

    // #5064 — COMMITTED PER ROW, not once for the whole batch, for the same reason
    // ExpireStalePaymentsHandler is: this sweep is a presumption ("no retry arrived in the grace
    // window"), never an authority, so a lost race here means an authoritative path genuinely settled the
    // row in the same instant — e.g. a late Monobank success superseding this same Failed row (#5060). A
    // single trailing SaveChangesAsync would have rolled back every OTHER legitimately-lapsed row in the
    // batch along with the one that lost its race.
    public async Task<int> HandleAsync(LapseFailedPaymentsCommand command, CancellationToken cancellationToken)
    {
        var lapsed = await _payments
            .GetLapsedFailuresAsync(command.Now - command.Grace, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (lapsed.Count == 0)
            return 0;

        var count = 0;
        var asked = 0;

        foreach (var payment in lapsed)
        {
            // #10905 (audit B2) — the lapse is a presumption ("no retry arrived"), so the provider is asked first: a payer who retried on the same
            // invoice and whose success webhook was lost is found here instead of being lapsed and charged. An unusable answer defers the lapse a tick.
            var check = await _monobank.CheckFailedAsync(payment, command.Now, cancellationToken).ConfigureAwait(false);
            if (check is not FailedPaymentCheck.StillFailed)
            {
                _logger.LogInformation(
                    "Payment {PaymentId} (tenant {TenantId}) not lapsed this tick: provider check says {Check}.",
                    payment.Id, payment.TenantId.Value, check);
                continue;
            }

            // #12366 — the same question for the LiqPay rail.
            if (CheckLiqPayChargeHandler.Applies(payment))
            {
                if (asked++ >= CheckLiqPayChargeHandler.AsksPerRun)
                    continue;

                if (!await _liqPay.MayCloseAsync(payment, command.Now - payment.FailedAt > command.Grace + UnansweredBound, command.Now, cancellationToken).ConfigureAwait(false))
                    continue;
            }

            payment.LapseAfterFailure(command.Now);

            if (await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
            {
                count++;

                // #10905 — the lapse is what releases the seat and cancels the membership purchase downstream, so WHICH refused payment lapsed, when it
                // was refused and with what code is the first thing asked afterwards. The invoice is the key to ask the provider about it.
                _logger.LogInformation(
                    "Payment {PaymentId} (order {OrderId}, tenant {TenantId}, provider {Provider}, invoice {InvoiceId}) lapsed {Grace} after it failed at {FailedAt} with {FailureCode}; unretried, so its consumers now release what it held (trigger: lapse sweep).",
                    payment.Id, payment.OrderId, payment.TenantId.Value, payment.Provider, payment.MonobankInvoiceId?.Value, command.Grace, payment.FailedAt, payment.FailureCode);
            }
            else
            {
                // The xmin token didn't match — an authoritative path (a late success, a host action)
                // moved this row past Failed between our read and our write. Not an error: left as that
                // writer settled it.
                _logger.LogInformation(
                    "Payment {PaymentId} (tenant {TenantId}) moved past Failed by another writer while the lapse sweep held it stale; left as settled.",
                    payment.Id, payment.TenantId.Value);
            }
        }

        return count;
    }
}
