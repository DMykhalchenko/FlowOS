// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// WalletCardToken/WalletId/WalletStatus/WalletMaskedPan carry monobank's walletData object, present
// only on invoices created with saveCardData (#2296/DEC-067) — a separate, additional webhook from the
// invoice's own payment-status callback (monobank sends both when tokenization is requested).
public sealed record ProcessMonobankCallbackCommand(
    string InvoiceId,
    string Status,
    string? FailureCode,
    string RawBody,
    string XSignBase64,
    string? WalletCardToken = null,
    string? WalletId = null,
    string? WalletStatus = null,
    string? WalletMaskedPan = null);

public sealed class ProcessMonobankCallbackHandler
{
    private readonly IPaymentRepository _repository;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankSignatureService _signature;
    private readonly SaveStoredPaymentMethodHandler _saveStoredPaymentMethod;
    private readonly IQueuedMonobankCallbackRepository _queuedCallbacks;
    private readonly ICredentialEncryptionService _encryption;
    private readonly ILogger<ProcessMonobankCallbackHandler> _logger;

    public ProcessMonobankCallbackHandler(
        IPaymentRepository repository, IOrderRepository orders,
        IPaymentProviderCredentialResolver credentials, IMonobankSignatureService signature,
        SaveStoredPaymentMethodHandler saveStoredPaymentMethod, IQueuedMonobankCallbackRepository queuedCallbacks,
        ICredentialEncryptionService encryption, ILogger<ProcessMonobankCallbackHandler> logger)
    {
        _repository = repository;
        _orders = orders;
        _credentials = credentials;
        _signature = signature;
        _saveStoredPaymentMethod = saveStoredPaymentMethod;
        _queuedCallbacks = queuedCallbacks;
        _encryption = encryption;
        _logger = logger;
    }

    public async Task HandleAsync(ProcessMonobankCallbackCommand command, CancellationToken cancellationToken)
    {
        // #5051 — the signature check needs a merchant token, because the key that validates it is behind
        // an authenticated endpoint (GET /api/merchant/pubkey requires X-Token) and that token is
        // per-tenant. So the payment is LOOKED UP first, to learn whose token to fetch the key with.
        //
        // The ordering rule this relaxes is "reject a forgery before touching any row", and it is relaxed
        // only as far as a READ: nothing below mutates anything until the signature has been verified.
        // The lookup leaks no oracle either — an unknown invoice and a verified one both answer 200.
        var payment = await _repository.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId(command.InvoiceId), cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            // #10905 — still 200 and still ignored, but no longer invisible: if an invoice was created and its id never saved on the payment,
            // a real payment would otherwise vanish without a trace.
            _logger.LogInformation(
                "Monobank callback for unknown invoice {InvoiceId} (status {Status}, errCode {ErrCode}) ignored; no payment carries this invoice id.",
                command.InvoiceId, command.Status, command.FailureCode);
            return; // Unknown invoice — monobank may send callbacks for invoices from other tools; safe to ignore.
        }

        // The PAYEE, not the tenant: the callback must be validated against the very connection that
        // minted the invoice (DEC-094 rule 1, the same rule CreateMonobankInvoiceHandler follows when it
        // resolves the token to create it). Under hoteling that is the event owner, not the venue.
        var order = await _orders.FindAsync(payment.OrderId, payment.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            // A payment whose order has vanished cannot name a payee, so there is no key to check the
            // signature against. UNVERIFIABLE, not invalid — and the difference decides the status code:
            // this is reached by an unauthenticated caller who merely knows an invoiceId, so throwing
            // would let one 500 the endpoint at will and would loop monobank's retries against a
            // condition no retry can fix (ADR-0009's IP-ban caveat). Say so and stop.
            _logger.LogError(
                "monobank callback for invoice {InvoiceId} (status {Status}) matched payment {PaymentId} on tenant {TenantId} whose order {OrderId} was not found; the callback cannot be verified and was ignored.",
                command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value, payment.OrderId);
            return;
        }

        // A studio may legally disconnect its provider once nothing is blocking-pending, and monobank's
        // walletData tokenization webhook (or a redelivery) can arrive after that — at which point the
        // resolver refuses with payment.provider_not_connected. Same reasoning as the order-not-found
        // branch above as far as the STATUS CODE goes — still 200, never a throw: this endpoint is
        // unauthenticated pre-signature, so anyone who has observed this invoiceId could otherwise
        // replay it at will, unbounded by monobank's own 3-attempt policy, which is exactly the
        // platform-wide IP-ban vector ADR-0009 warns about (not "forever" from monobank's own
        // redelivery, which the ADR and ReconcileMonobankInvoicesCommand both confirm is bounded to 3
        // — the risk is an attacker who isn't bound by that count at all).
        //
        // #5887 — but unlike the order-not-found case, this one IS potentially recoverable: the
        // credential may resolve again (a transient disconnect, or the narrow #4601 race). So rather
        // than dropping the callback outright, its verified-later replay is QUEUED: the raw body and
        // signature are held (encrypted — see QueuedMonobankCallback) for ReconcileMonobankInvoicesHandler's
        // replay sweep to re-verify and apply once the credential resolves, bounded by the sweep's own
        // MaxAge so a permanently-departed studio's queue entry does not accumulate forever either.
        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentials
                .ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(
                ex, "monobank callback for invoice {InvoiceId} (status {Status}, payment {PaymentId}, tenant {TenantId}, payee {Payee}) could not resolve the payee's credential; queueing the callback for replay once it does.",
                command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value, order.Payee);
            await QueueForReplayAsync(payment, order.Payee, command, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!await _signature.VerifySignatureAsync(
                command.RawBody, command.XSignBase64, credential.PlaintextCredential, cancellationToken).ConfigureAwait(false))
        {
            // #10905 — a refusal that left no trace made a forged callback and a genuine one rejected by a rotated key look the same.
            _logger.LogWarning(
                "Monobank callback for invoice {InvoiceId} (status {Status}, errCode {ErrCode}, payment {PaymentId}, tenant {TenantId}) failed signature verification.",
                command.InvoiceId, command.Status, command.FailureCode, payment.Id, payment.TenantId.Value);
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvalidSignature);
        }

        // #10905 — what the verified callback carried, and what it found: the one line that says in which order the provider's words arrived
        // (prod 19.11: a `failure`, then a `success` three minutes later, and nothing in the log said so).
        _logger.LogInformation(
            "Monobank callback verified for invoice {InvoiceId}: status {Status}, errCode {ErrCode}, payment {PaymentId} (order {OrderId}, tenant {TenantId}) is {PaymentStatus}.",
            command.InvoiceId, command.Status, command.FailureCode, payment.Id, payment.OrderId, payment.TenantId.Value, payment.Status);

        var now = DateTimeOffset.UtcNow;

        // #5064 — the wallet-creation side effect runs BEFORE the payment transition below, not after:
        // SaveStoredPaymentMethodHandler.HandleAsync (via StoredPaymentMethodRepository.TryAddAsync) calls
        // its OWN immediate SaveChangesAsync on this SAME shared DbContext. If `payment` were already
        // dirty at that point (ApplyPaymentStatus already ran), that unrelated save would ALSO flush
        // payment's pending update — and if a concurrent writer had already settled the row, this early,
        // unplanned save would throw DbUpdateConcurrencyException with nothing here to catch it, crashing
        // the handler before it ever reaches the retry logic below. Running this first, while `payment` is
        // still Unchanged, means that save can only ever fail for ITS OWN reason (the unique-token
        // violation TryAddAsync already handles), never for payment's.
        var isWalletCreation = MonobankCallbackApplier.IsWalletCreation(command.WalletStatus, command.WalletCardToken);
        if (!payment.IsClientErased && MonobankCallbackApplier.ShouldStoreCard(command.WalletStatus, command.WalletCardToken, command.Status))
        {
            var display = MonobankCallbackApplier.ParseMaskedPan(command.WalletMaskedPan);
            await _saveStoredPaymentMethod.HandleAsync(
                new SaveStoredPaymentMethodCommand(
                    payment.TenantId, payment.ClientId, PaymentProvider.Monobank,
                    new ProviderToken(command.WalletCardToken!), display),
                cancellationToken).ConfigureAwait(false);
        }

        var hasPaymentStatus = !string.IsNullOrEmpty(command.Status);
        var outcome = MonobankCallbackApplier.ApplyPaymentStatus(payment, command.Status, command.FailureCode, command.RawBody, hasPaymentStatus, now, _logger, command.InvoiceId);

        // An empty Status is legitimate only for a wallet-creation ping. A callback that carries neither
        // a payment status nor a wallet-created event is genuinely unexpected — a malformed payload or a
        // garbled status field — and would otherwise leave the payment silently Pending forever with no
        // trace. Surface it rather than swallow it (#2371).
        if (!hasPaymentStatus && !isWalletCreation)
            _logger.LogWarning(
                "Monobank callback for invoice {InvoiceId} carried neither a payment status nor a wallet-created event (WalletStatus={WalletStatus}); payment left unchanged.",
                command.InvoiceId, command.WalletStatus);

        // #5064 — Payment now carries an xmin concurrency token: PaymentExpiryWorker (or another
        // authoritative writer) can settle this exact row between our read above and this write. Reload
        // and reapply ONCE — Payment.IsSettleable already accepts a re-application against whatever the
        // winner left behind (Pending or Expired), so replaying the SAME status transition is safe and
        // idempotent. The wallet-creation side effect above is NOT re-run on retry: it already succeeded
        // against this same tracked DbContext and rides along into the retry's commit unchanged: running
        // it a second time would risk a duplicate write against a row that never actually rolled back.
        if (!await _repository.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            var reloaded = await _repository
                .FindByMonobankInvoiceIdAsync(new MonobankInvoiceId(command.InvoiceId), cancellationToken)
                .ConfigureAwait(false);

            if (reloaded is null)
            {
                _logger.LogWarning(
                    "Monobank callback for invoice {InvoiceId} (status {Status}, payment {PaymentId}, tenant {TenantId}): the payment was gone when the retry reloaded it; the transition was not applied.",
                    command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value);
                return; // gone by the time we retried — nothing left to apply the transition to.
            }

            var recorded = true;
            if (MonobankCallbackApplier.ApplyPaymentStatus(reloaded, command.Status, command.FailureCode, command.RawBody, hasPaymentStatus, now, _logger, command.InvoiceId) is MonobankStatusOutcome.AcceptedByHand && command.Status is "success")
                recorded = await PaidTwice.RecordAsync(_repository, reloaded, command.RawBody, now, _logger, cancellationToken).ConfigureAwait(false);

            // Bounded to one retry: a 500 here risks ADR-0009's IP-ban caveat, so the callback is answered 200 and held for the replay.
            var saved = await _repository.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false);
            if (!saved)
                _logger.LogWarning(
                    "Monobank callback for invoice {InvoiceId} (status {Status}, payment {PaymentId}, tenant {TenantId}) lost the concurrency race twice; not applied.",
                    command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value);

            // #12385 — monobank does not redeliver what it was answered 200 for, and the status sweep asks only about Pending rows.
            if (!saved || !recorded)
                await QueueForReplayAsync(payment, order.Payee, command, cancellationToken).ConfigureAwait(false);
        }
        else if (outcome is MonobankStatusOutcome.AcceptedByHand && command.Status is "success"
            && !await PaidTwice.RecordAsync(_repository, payment, command.RawBody, now, _logger, cancellationToken).ConfigureAwait(false))
        {
            await QueueForReplayAsync(payment, order.Payee, command, cancellationToken).ConfigureAwait(false);
        }
    }

    // #5887 (review) — a queued row is never an upsert: see QueuedMonobankCallback's own comment for why "latest delivery wins" is unsafe both against a
    // redelivering attacker (this endpoint is unauthenticated pre-signature) and against Monobank's own unordered delivery (a stale `failure` must never
    // overwrite an already-queued `success`).
    //
    // #10905 (audit B1) — and "first delivery wins" was unsafe the other way: a `success` arriving behind a queued `failure` or `processing` was dropped
    // here, the replay applied only the failure, and the Pending-only sweep never asked Monobank again. So each DISTINCT body is queued (a verbatim
    // redelivery is a no-op), up to QueuedMonobankCallback.MaxPerInvoiceKind per (tenant, invoice, kind): the cap keeps an unauthenticated caller who merely knows an invoice
    // id from growing storage without limit, which is what the old one-row rule was for. The checks run BEFORE encrypting so a flood of redeliveries costs
    // one lookup, not one DataProtection call each.
    private async Task QueueForReplayAsync(
        Payment payment, ConnectionOwner payee, ProcessMonobankCallbackCommand command, CancellationToken cancellationToken)
    {
        var invoiceId = new MonobankInvoiceId(command.InvoiceId);
        var isWalletCallback = MonobankCallbackApplier.IsWalletCreation(command.WalletStatus, command.WalletCardToken);
        var bodyHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(command.RawBody)));

        if (await _queuedCallbacks.ExistsAsync(payment.TenantId, invoiceId, isWalletCallback, bodyHash, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Monobank callback for invoice {InvoiceId} (status {Status}, payment {PaymentId}, tenant {TenantId}) was not queued: this exact body is already in the queue.",
                command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value);
            return;
        }

        var held = await _queuedCallbacks.CountAsync(payment.TenantId, invoiceId, isWalletCallback, cancellationToken).ConfigureAwait(false);
        if (held >= QueuedMonobankCallback.MaxPerInvoiceKind)
        {
            // Dropped on purpose, but never silently: past the cap a genuine delivery is indistinguishable from a flood, and it is how a settlement could still be lost.
            _logger.LogWarning(
                "Monobank callback for invoice {InvoiceId} (status {Status}, payment {PaymentId}, tenant {TenantId}) was not queued: the queue already holds {Held} deliveries for this invoice (cap {Cap}).",
                command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value, held, QueuedMonobankCallback.MaxPerInvoiceKind);
            return;
        }

        var cipherText = _encryption.Encrypt(command.RawBody, payee);
        var queued = QueuedMonobankCallback.Received(
            payment.TenantId, invoiceId, payment.Id, isWalletCallback, bodyHash, cipherText, command.XSignBase64, DateTimeOffset.UtcNow);

        // Race with a concurrent delivery of the SAME body is fine either way: whichever writer's insert commits first is
        // the one the replay sweep will find, and the other's TryAddAsync simply returns false.
        var added = await _queuedCallbacks.TryAddAsync(queued, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "Monobank callback for invoice {InvoiceId} (status {Status}, payment {PaymentId}, tenant {TenantId}) queued for replay (added {Added}).",
            command.InvoiceId, command.Status, payment.Id, payment.TenantId.Value, added);
    }
}
