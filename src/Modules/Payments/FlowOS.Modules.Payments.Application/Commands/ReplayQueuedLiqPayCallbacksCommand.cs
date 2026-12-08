// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #10937 B6 — the replay sweep for QueuedLiqPayCallback, the LiqPay twin of ReconcileMonobankInvoicesHandler.HandleReplayAsync (#5887). MaxAge bounds how long a
// permanently-departed payee's queue entry is retried before it is dropped as Expired.
public sealed record ReplayQueuedLiqPayCallbacksCommand(DateTimeOffset Now, TimeSpan MaxAge, int BatchSize = 50);

public sealed class ReplayQueuedLiqPayCallbacksHandler
{
    private readonly IQueuedLiqPayCallbackRepository _queued;
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly ILiqPaySignatureService _signature;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ProcessLiqPayCallbackHandler _process;
    private readonly ILogger<ReplayQueuedLiqPayCallbacksHandler> _logger;

    public ReplayQueuedLiqPayCallbacksHandler(
        IQueuedLiqPayCallbackRepository queued, IPaymentRepository payments, IOrderRepository orders,
        IPaymentProviderCredentialResolver credentials, ILiqPaySignatureService signature, ICredentialEncryptionService encryption,
        ProcessLiqPayCallbackHandler process, ILogger<ReplayQueuedLiqPayCallbacksHandler> logger)
    {
        _queued = queued;
        _payments = payments;
        _orders = orders;
        _credentials = credentials;
        _signature = signature;
        _encryption = encryption;
        _process = process;
        _logger = logger;
    }

    /// <returns>How many queued callbacks this call actually REPLAYED (verified and applied).</returns>
    public async Task<int> HandleAsync(ReplayQueuedLiqPayCallbacksCommand command, CancellationToken cancellationToken)
    {
        var pending = await _queued.GetPendingAsync(command.BatchSize, cancellationToken).ConfigureAwait(false);
        var replayed = 0;

        // Per-row isolation (#5073): one entry whose payee never reconnects must not block the younger ones behind it.
        foreach (var queued in pending)
        {
            try
            {
                replayed += await ReplayOneAsync(queued, command.Now, command.MaxAge, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(
                    ex, "Queued LiqPay callback {QueuedId} for order {OrderId} (tenant {TenantId}) failed to replay; left pending for the next sweep.",
                    queued.Id, queued.ProviderOrderRef, queued.TenantId.Value);
            }
        }

        return replayed;
    }

    private async Task<int> ReplayOneAsync(QueuedLiqPayCallback queued, DateTimeOffset now, TimeSpan maxAge, CancellationToken cancellationToken)
    {
        if (now - queued.ReceivedAt > maxAge)
        {
            _logger.LogWarning(
                "Queued LiqPay callback {QueuedId} for order {OrderId} (payment {PaymentId}, tenant {TenantId}, received {ReceivedAt}) was never applied within its age bound; dropped.",
                queued.Id, queued.ProviderOrderRef, queued.PaymentId, queued.TenantId.Value, queued.ReceivedAt);
            return await ResolveAsync(queued, q => q.MarkExpired(now), cancellationToken).ConfigureAwait(false);
        }

        var payment = await _payments.FindByProviderOrderRefAsync(queued.TenantId, queued.ProviderOrderRef, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            _logger.LogWarning(
                "Queued LiqPay callback {QueuedId} for order {OrderId} (tenant {TenantId}) dropped: no payment carries this reference any more.",
                queued.Id, queued.ProviderOrderRef, queued.TenantId.Value);
            return await ResolveAsync(queued, q => q.MarkExpired(now), cancellationToken).ConfigureAwait(false);
        }

        // The same fallback the live handler makes: a payment whose order cannot be found is verified against the venue's own credential.
        var order = await _orders.FindAsync(payment.OrderId, payment.TenantId, cancellationToken).ConfigureAwait(false);
        var payee = order?.Payee ?? ConnectionOwner.Studio(queued.TenantId);

        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentials.ResolveAsync(payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogInformation(
                "Queued LiqPay callback {QueuedId} for order {OrderId} (payment {PaymentId}, tenant {TenantId}): the credential of payee {Payee} still does not resolve ({Code}); left pending.",
                queued.Id, queued.ProviderOrderRef, payment.Id, payment.TenantId.Value, payee, ex.Message);
            return 0;
        }

        // A decrypt failure is rethrown to the sweep, which logs it and leaves the entry Pending: a transient key or store error must not discard a genuine settlement.
        var data = _encryption.Decrypt(queued.DataCipherText, payee);

        // The queue defers verification, it never weakens it — only a payload that verifies against a NOW-resolvable credential is ever applied.
        if (!_signature.VerifySignature(data, queued.Signature, credential.PlaintextCredential)
            || !LiqPayCallbackPayload.TryParse(data, out var payload) || payload.OrderId != queued.ProviderOrderRef)
        {
            _logger.LogWarning(
                "Queued LiqPay callback {QueuedId} for order {OrderId} (payment {PaymentId}, tenant {TenantId}) failed verification on replay; discarding as tampered or stale.",
                queued.Id, queued.ProviderOrderRef, payment.Id, payment.TenantId.Value);
            return await ResolveAsync(queued, q => q.MarkVerificationFailed(now), cancellationToken).ConfigureAwait(false);
        }

        // The very handler a live delivery goes through, so the replay cannot drift from it; it verifies again and applies the same transition.
        var (_, applied) = await _process.ProcessAsync(
            new ProcessLiqPayCallbackCommand(
                queued.TenantId, data, queued.Signature, payload.OrderId, payload.Status, payload.FailureCode,
                payload.CardToken, payload.CardMask, payload.CardBrand, payload.AmountKopecks),
            cancellationToken).ConfigureAwait(false);

        // #12366 — the queued body may be the only copy of this word: it stays pending until the ledger holds it.
        if (!applied)
            return 0;

        queued.MarkReplayed(now);
        await _queued.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "Queued LiqPay callback {QueuedId} for order {OrderId} (payment {PaymentId}, tenant {TenantId}, status {Status}) replayed.",
            queued.Id, queued.ProviderOrderRef, payment.Id, payment.TenantId.Value, payload.Status);
        return 1;
    }

    private async Task<int> ResolveAsync(QueuedLiqPayCallback queued, Action<QueuedLiqPayCallback> transition, CancellationToken cancellationToken)
    {
        transition(queued);
        await _queued.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return 0;
    }
}
