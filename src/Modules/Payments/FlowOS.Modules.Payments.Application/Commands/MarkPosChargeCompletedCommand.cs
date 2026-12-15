// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2872 — the bank confirmed the in-person charge (PrivatBank's check.php; monobank's status read, #6408);
// record the bank reference and settle the Payment.
// Idempotent at the aggregate (a repeated poll on an already-settled charge is a no-op).
// #6408 — ReportedAmountKopecks is what the bank says it charged (monobank's status read carries it; PrivatBank's
// check.php result is not read for it). A settled row whose amount differs is still settled — the money is real —
// and then flagged RefundOwed(amount_mismatch) in the same commit (#5889).
public sealed record MarkPosChargeCompletedCommand(
    TenantId TenantId, PaymentId PaymentId, string BankReference, long? ReportedAmountKopecks = null);

public sealed class MarkPosChargeCompletedHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly ILogger<MarkPosChargeCompletedHandler> _logger;

    public MarkPosChargeCompletedHandler(
        IPaymentRepository payments, IOrderRepository orders, IPaymentProviderConnectionRepository connections,
        ILogger<MarkPosChargeCompletedHandler>? logger = null)
    {
        _payments = payments;
        _orders = orders;
        _connections = connections;
        _logger = logger ?? NullLogger<MarkPosChargeCompletedHandler>.Instance;
    }

    public async Task HandleAsync(MarkPosChargeCompletedCommand command, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        var now = DateTimeOffset.UtcNow;

        // #4606 — a confirmed charge is the bank answering against the payee's own credential (PrivatBank's clid
        // and signing key; monobank's merchant token), so the bank demonstrably holds and accepts it: exactly
        // what earns LastVerifiedAt (#3388), and until now nothing on this rail could ever stamp it.
        // Deliberately NOT extended to MarkPosChargeFailed: a failure code is also what a REJECTED
        // credential returns, so it proves the opposite of what the stamp claims.
        // The owner is the order's payee (D52-X49) — the same connection InitiatePosCharge required to be
        // Connected before the terminal handoff started.
        // #6407 — the terminal THIS payment was taken on, not PrivatBank's by assumption: a confirmed monobank
        // Tap-to-Phone charge proves the monobank connection, and stamping PrivatBank's would verify a
        // credential nobody used. A POS row always carries its provider (InitiatePosCharge sets it).
        var connection = payment.Provider is { } provider
            ? await _connections
                .FindAsync(await _orders.PayeeOfAsync(command.TenantId, payment.OrderId, cancellationToken).ConfigureAwait(false), provider, cancellationToken)
                .ConfigureAwait(false)
            : null;

        // Stamped AFTER the transition, not before: MarkPosChargeCompleted still throws on a blank bank
        // reference or a payment that never initiated a POS charge, and both repositories share one scoped
        // PaymentsDbContext — so a stamp written first survives the throw as a tracked dirty entity and
        // commits on whatever SaveChanges runs next in the circuit, recording a credential as
        // provider-verified on the exact path where the provider result was unusable. Still stamped when
        // the transition is an idempotent no-op: a repeat check.php result is fresh proof the credential
        // works, the same reading ProcessLiqPayCallbackCommand takes.
        Complete(payment, command.BankReference, now);
        ProviderReportedAmount.Flag(payment, command.ReportedAmountKopecks, now, _logger, command.BankReference);

        // #5064 — Payment now carries an xmin concurrency token: PaymentExpiryWorker (or another
        // authoritative writer) can settle this exact row between our read above and this write.
        // MarkPosChargeCompleted is already idempotent (a repeat check.php result on an already-settled
        // charge is a no-op), so a lost race reloads and reapplies once.
        if (!await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            var reloaded = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("payment.not_found");

            Complete(reloaded, command.BankReference, now);
            ProviderReportedAmount.Flag(reloaded, command.ReportedAmountKopecks, now, _logger, command.BankReference);

            if (!await _payments.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
        }

        // #5064 — committed on its OWN, after the payment side is known-settled, rather than bundled into
        // the same save as before. Two reasons: it preserves the ORIGINAL "after the transition, not
        // before" ordering (a throw from MarkPosChargeCompleted must not leave a stray verified stamp for
        // whatever commits on this scope next), and it avoids DomainEventOutboxInterceptor draining-and-
        // clearing this stamp's PaymentProviderVerified event during a failed first payment-save attempt
        // that then never actually persists it (same bug class ProcessLiqPayCallbackCommand had).
        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
        {
            connection.MarkVerified(now);
            await _connections.TrySaveVerificationStampAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // #10905 (audit H5) — a charge the bank reported failed and then reports paid after the grace lapse is owed back; inside the grace it completes (#11263). The aggregate decides which.
    private static void Complete(Payment payment, string bankReference, DateTimeOffset now)
    {
        if (payment.Status is PaymentStatus.Failed)
            payment.MarkPosChargeCompletedAfterFailure(bankReference, now);
        else
            payment.MarkPosChargeCompleted(bankReference, now);
    }
}
