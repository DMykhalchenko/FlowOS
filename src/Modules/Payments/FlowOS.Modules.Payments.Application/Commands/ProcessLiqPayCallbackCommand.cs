// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// CardToken/CardMask/CardBrand carry LiqPay's reusable token fields (token/sender_card_mask2/
// sender_card_type), present only on an action:pay + recurringbytoken:1 checkout's callback (#2296/DEC-067).
public sealed record ProcessLiqPayCallbackCommand(
    TenantId TenantId,
    string Data,
    string Signature,
    string OrderId,
    string Status,
    string? FailureCode,
    string? CardToken = null,
    string? CardMask = null,
    string? CardBrand = null,
    long? ReportedAmountKopecks = null);

/// <summary>
/// #10937 B11 — whether a LiqPay `sandbox` status counts as a settlement. It means «a test payment, no money moved»: a studio whose LiqPay merchant is in test mode (or connected sandbox keys) would
/// otherwise get real bookings, memberships and orders marked paid. Off by default and off in production; a non-production environment turns it on to walk the pay path end to end. The same
/// policy the platform's own billing has had since #3211 (<c>BillingReconcileOptions.AllowSandboxSuccess</c>).
/// </summary>
public sealed record LiqPayCallbackPolicy(bool AllowSandboxSuccess)
{
    public static LiqPayCallbackPolicy Default { get; } = new(AllowSandboxSuccess: false);
}

public sealed class ProcessLiqPayCallbackHandler
{
    private const string SandboxIgnoredStatus = "sandbox_ignored";

    private readonly IPaymentRepository _repository;
    private readonly IOrderRepository _orders;
    private readonly ILiqPaySignatureService _signatureService;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;
    private readonly SaveStoredPaymentMethodHandler _saveStoredPaymentMethod;
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly ILogger<ProcessLiqPayCallbackHandler> _logger;
    private readonly LiqPayCallbackPolicy _policy;
    private readonly IQueuedLiqPayCallbackRepository? _queuedCallbacks;
    private readonly ICredentialEncryptionService? _encryption;
    private readonly TimeProvider _clock;

    // #10937 B6 — the queue, the encryption its body needs and the clock are trailing and optional so a caller that never reaches the unresolved-credential branch
    // (a unit test of the settlement path) need not build them; the composition root always supplies all three, and without a queue that branch logs what it cannot hold.
    public ProcessLiqPayCallbackHandler(
        IPaymentRepository repository, IOrderRepository orders, ILiqPaySignatureService signatureService,
        IPaymentProviderCredentialResolver credentialResolver, SaveStoredPaymentMethodHandler saveStoredPaymentMethod,
        IPaymentProviderConnectionRepository connections, ILogger<ProcessLiqPayCallbackHandler> logger,
        LiqPayCallbackPolicy? policy = null,
        IQueuedLiqPayCallbackRepository? queuedCallbacks = null, ICredentialEncryptionService? encryption = null, TimeProvider? clock = null)
    {
        _queuedCallbacks = queuedCallbacks;
        _encryption = encryption;
        _clock = clock ?? TimeProvider.System;
        _policy = policy ?? LiqPayCallbackPolicy.Default;
        _logger = logger;
        _repository = repository;
        _orders = orders;
        _signatureService = signatureService;
        _credentialResolver = credentialResolver;
        _saveStoredPaymentMethod = saveStoredPaymentMethod;
        _connections = connections;
    }

    public async Task<PaymentDto> HandleAsync(ProcessLiqPayCallbackCommand command, CancellationToken cancellationToken)
        => (await ProcessAsync(command, cancellationToken).ConfigureAwait(false)).Payment;

    // #12366 — Applied is false when the provider's word is still not on the ledger: the replay then keeps its queued copy.
    internal async Task<(PaymentDto Payment, bool Applied)> ProcessAsync(ProcessLiqPayCallbackCommand command, CancellationToken cancellationToken)
    {
        // #10937 B11 — a `sandbox` status settles nothing unless the environment allows it: from here on it is an unrecognised status, which leaves the payment unchanged and says so.
        var reportedStatus = command.Status;
        if (command.Status is "sandbox" && !_policy.AllowSandboxSuccess)
            command = command with { Status = SandboxIgnoredStatus };

        // #4544 — the callback must be verified with the key the CHARGE was signed with, which is the
        // order's payee (DEC-094 rule 1) and no longer the venue by default. The provider knows only its
        // own reference, so the row is looked up FIRST and the party read off the obligation behind it.
        //
        // The lookup moving ahead of the signature check does not weaken the gate: nothing is mutated
        // before it, and the two refusals keep their original precedence — an unsigned caller is told
        // `payment.invalid_signature` whether or not the reference it guessed exists, so this is no more
        // of an existence oracle than it was before. A reference with no row falls back to the venue's
        // key purely so that ordering can be preserved.
        var payment = await _repository.FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        var payeeOrder = payment is null
            ? null
            : await _orders.FindAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        var payee = payeeOrder?.Payee ?? ConnectionOwner.Studio(command.TenantId);

        // #5901 — the mirror of #5887 on the Monobank rail: the resolver refuses with
        // payment.provider_not_connected when the payee has disconnected, and this endpoint is anonymous
        // pre-signature, so letting that propagate would let anyone who knows an order id 500 it at will
        // (ADR-0009's IP-ban caveat). The callback is UNVERIFIABLE, not invalid: nothing is applied now, the
        // payment is reported as it stands. #10937 B6 — and, as on the Monobank rail, the delivery is HELD for
        // replay (QueuedLiqPayCallback) instead of dropped, so a genuine settlement landing in this window is
        // applied once the credential resolves again.
        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentialResolver.ResolveAsync(payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (payment is null)
        {
            // #10905 — no payment carries this reference and no credential can verify the caller: indistinguishable from a forged callback, refused the same way.
            _logger.LogWarning(
                ex, "LiqPay callback for order {OrderId} (status {Status}, tenant {TenantId}) names no known payment and the venue's credential could not be resolved; refused as unverifiable.",
                command.OrderId, command.Status, command.TenantId.Value);
            throw new InvalidOperationException("payment.invalid_signature");
        }
        catch (InvalidOperationException ex) when (payment is not null)
        {
            _logger.LogError(
                ex, "LiqPay callback for order {OrderId} (status {Status}, payment {PaymentId}, tenant {TenantId}, payee {Payee}) could not resolve the payee's credential; the callback cannot be verified now and is queued for replay once it can.",
                command.OrderId, command.Status, payment.Id, command.TenantId.Value, payee);
            await QueueForReplayAsync(payment, payee, command, cancellationToken).ConfigureAwait(false);
            return (PaymentDto.From(payment), false);
        }

        if (!_signatureService.VerifySignature(command.Data, command.Signature, credential.PlaintextCredential))
        {
            // #10905 — a refused callback left no trace, so a forgery and a genuine callback rejected after a key change read the same.
            _logger.LogWarning(
                "LiqPay callback for order {OrderId} (status {Status}, tenant {TenantId}) failed signature verification; payment {PaymentId}.",
                command.OrderId, command.Status, command.TenantId.Value, payment?.Id);
            throw new InvalidOperationException("payment.invalid_signature");
        }

        if (payment is null)
        {
            _logger.LogWarning(
                "LiqPay callback for order {OrderId} (status {Status}, tenant {TenantId}) was correctly signed but no payment carries this order reference.",
                command.OrderId, command.Status, command.TenantId.Value);
            throw new InvalidOperationException("payment.not_found");
        }

        // #10905 — what the verified callback carried and what it found: the line that tells, afterwards, in which order the provider's words arrived.
        _logger.LogInformation(
            "LiqPay callback verified for order {OrderId}: status {Status}, errCode {ErrCode}, payment {PaymentId} (order {OrderRef}, tenant {TenantId}) is {PaymentStatus}.",
            command.OrderId, command.Status, command.FailureCode, payment.Id, payment.OrderId, command.TenantId.Value, payment.Status);

        var now = DateTimeOffset.UtcNow;

        // The signature above validated against the tenant's own private key, so LiqPay demonstrably holds
        // and accepts this connection's credential — the only thing that earns LastVerifiedAt (#3388). No
        // row means the credential came from the platform-wide dev fallback (ADR-0009), which belongs to no
        // tenant connection.
        var connection = await _connections
            // #4544 — the same party whose key just verified the signature, so the stamp lands on the rail
            // that actually took the money rather than on the venue's.
            .FindAsync(payee, PaymentProvider.LiqPay, cancellationToken)
            .ConfigureAwait(false);

        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
        {
            connection.MarkVerified(now);
            RecordMode(connection, reportedStatus, now);

            // #5064 — committed on its OWN, decoupled from payment's save cycle below, rather than bundled
            // into the same transaction as before. Payment now carries an xmin concurrency token and may
            // need a reload-and-retry that reuses this same DbContext; DomainEventOutboxInterceptor drains
            // a tracked aggregate's events on EVERY SaveChanges call, success or not — so if this stamp's
            // event stayed bundled with payment's save, a failed first attempt would drain-and-clear
            // connection's PaymentProviderVerified event during that attempt's rollback, and a bare retry
            // would then commit the STAMP with no event left to show for it. The verification fact is
            // independent of the payment's own outcome anyway — LiqPay demonstrably accepted this
            // credential whether or not the payment write itself eventually settles.
            // AUD-PAYM-028 — a lost stamp race is not worth a payment: the other callback stamped the same row.
            await _connections.TrySaveVerificationStampAsync(cancellationToken).ConfigureAwait(false);
        }

        var (current, applied) = await SettleAsync(payment, command, now, cancellationToken).ConfigureAwait(false);

        // #12366 — LiqPay does not redeliver what it was answered 200 for, so a word that lost every save is held here.
        if (!applied)
            await QueueForReplayAsync(payment, payee, command, cancellationToken).ConfigureAwait(false);

        return (PaymentDto.From(current), applied);
    }

    // #10997 — only `sandbox` and `success` say which mode the account is in; every other status leaves what was known.
    private static bool RecordMode(PaymentProviderConnection connection, string status, DateTimeOffset now)
        => status is "sandbox" or "success" && connection.RecordProviderMode(status is "sandbox", now);

    // #10997 — the same fact learned from the status the sweeps ask for, which carries no signature to verify.
    internal async Task RecordModeAsync(ConnectionOwner payee, string status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindAsync(payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (connection is { Status: PaymentProviderConnectionStatus.Connected } && RecordMode(connection, status, now))
            await _connections.TrySaveVerificationStampAsync(cancellationToken).ConfigureAwait(false);
    }

    // #12366 — the one path a provider's word takes onto the ledger, shared by the verified callback and the status the sweeps ask for.
    internal async Task<(Payment Payment, bool Applied)> SettleAsync(
        Payment payment, ProcessLiqPayCallbackCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Idempotency: if already processed, return current state without re-applying the transition.
        //
        // #3417 — asks the aggregate rather than testing for Pending itself. An Expired payment has NOT
        // been processed: the sweep only presumed the checkout was abandoned, and this callback is the
        // provider saying otherwise. Comparing against Pending here would have swallowed the settlement
        // one layer above the domain guard that was widened to accept it, and the studio would have taken
        // money FlowOS never recorded.
        //
        // #5886 — a `success`/`sandbox` callback arriving on an already-Failed row is a THIRD case, not
        // "already processed": LiqPay's delivery carries no ordering guarantee either, so a stale
        // `failure` can land before this fresher `success` for the same order (the mirror of #5060 on the
        // Monobank rail). Before this, IsSettleable's blanket false swallowed it here — no event, no log
        // line, nothing (the "mirror gap" the bug names). ApplyPaymentStatusAsync now routes this shape to
        // MarkCompletedByLiqPayAfterFailure instead of the generic MarkCompleted.
        if (payment.IsAcceptedByHandOverOnlineCheckout && command.Status is "success" or "sandbox" or "reversed")
        {
            if (command.Status is "reversed")
            {
                AcceptedByHandWarning.Log(_logger, payment, command.Status, command.OrderId);
                return (payment, true);
            }

            return (payment, await PaidTwice.RecordAsync(_repository, payment, command.Data, now, _logger, cancellationToken).ConfigureAwait(false));
        }

        if (!payment.IsSettleable && !IsLateSuccessAfterFailure(payment, command) && !IsReversalOfSettled(payment, command))
        {
            _logger.LogInformation(
                "LiqPay callback for order {OrderId} (status {Status}) ignored: payment {PaymentId} (tenant {TenantId}) is already {PaymentStatus} and this delivery changes nothing.",
                command.OrderId, command.Status, payment.Id, command.TenantId.Value, payment.Status);
            return (payment, true);
        }

        // #5064 — the card-token side effect runs BEFORE the payment transition below, not after:
        // SaveStoredPaymentMethodHandler.HandleAsync (via StoredPaymentMethodRepository.TryAddAsync) calls
        // its OWN immediate SaveChangesAsync on this SAME shared DbContext. If `payment` were already
        // dirty at that point, that unrelated save would ALSO flush payment's pending update — and if a
        // concurrent writer had already settled the row, this early, unplanned save would throw
        // DbUpdateConcurrencyException with nothing here to catch it, crashing the handler before it ever
        // reaches the retry logic below.
        if (!payment.IsClientErased && command.Status is "success" or "sandbox" && !string.IsNullOrWhiteSpace(command.CardToken))
        {
            var display = ParseCardMask(command.CardMask, command.CardBrand);
            await _saveStoredPaymentMethod.HandleAsync(
                new SaveStoredPaymentMethodCommand(
                    command.TenantId, payment.ClientId, PaymentProvider.LiqPay,
                    new ProviderToken(command.CardToken), display),
                cancellationToken).ConfigureAwait(false);
        }

        await ApplyPaymentStatusAsync(payment, command, now, cancellationToken).ConfigureAwait(false);

        // #5064 — Payment now carries an xmin concurrency token: PaymentExpiryWorker (or another
        // authoritative writer) can settle this exact row between our read above and this write. Reload
        // and reapply ONCE — Payment.IsSettleable already accepts a re-application against whatever the
        // winner left behind (Pending or Expired). The wallet/card-token side effect above is NOT re-run
        // on retry: it already succeeded against this same tracked DbContext and rides along into the
        // retry's commit unchanged — running it again would risk a duplicate write against a row that
        // never actually rolled back. connection.MarkVerified already committed on its own above, entirely
        // independent of this retry.
        if (!await _repository.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            var reloaded = await _repository
                .FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken)
                .ConfigureAwait(false);

            if (reloaded is null)
                return (payment, true); // gone by the time we retried — nothing left to apply to.

            // #12365 — the writer that won the race was the host's manual accept.
            var recorded = true;
            if (reloaded.IsAcceptedByHandOverOnlineCheckout && command.Status is "success" or "sandbox")
                recorded = await PaidTwice.RecordAsync(_repository, reloaded, command.Data, now, _logger, cancellationToken).ConfigureAwait(false);

            if (reloaded.IsSettleable || IsLateSuccessAfterFailure(reloaded, command) || IsReversalOfSettled(reloaded, command))
                await ApplyPaymentStatusAsync(reloaded, command, now, cancellationToken).ConfigureAwait(false);

            // Bounded to one retry; the caller holds the word for later (#12366).
            var saved = await _repository.TrySaveConcurrentlyAsync(reloaded, cancellationToken).ConfigureAwait(false);
            if (!saved)
                _logger.LogWarning(
                    "LiqPay status {Status} for order {OrderId} (payment {PaymentId}, tenant {TenantId}) lost the concurrency race twice; not applied.",
                    command.Status, command.OrderId, payment.Id, command.TenantId.Value);

            return (reloaded, saved && recorded);
        }

        return (payment, true);
    }

    // #3832 — the failure branch is a WHITELIST, not an else: LiqPay posts to this callback on
    // intermediate statuses too (wait_secure, 3ds_verify, otp_verify, processing, try_again,
    // hold_wait…), and none of those is a refusal. The catch-all marked such a payment Failed while its
    // checkout was still live — already wrong, and merely invisible while nothing consumed
    // PaymentFailed. It stops being invisible the moment a subscriber acts on the event:
    // ReleaseSeatOnPaymentFailedHandler cancels the student's booking mid-3DS, the cancellation voids
    // the order, and the genuine "success" that follows is then swallowed by the IsSettleable guard
    // above — the bank has the money and FlowOS records neither the settlement nor the seat. An
    // unrecognised status therefore leaves the payment UNCHANGED and says so: guessing "failed" from an
    // unknown word is the one answer that cannot be walked back.
    // #5886 — the ONE predicate both the top-level idempotency guard and the retry path ask, so they
    // cannot drift onto two different ideas of "this is the late-success case" the way #3417's own comment
    // on Payment.IsSettleable warns against.
    // #10937 B6 — held, never upserted, for the reasons QueuedLiqPayCallback states: one row per distinct body, at most MaxPerOrderRef per (tenant, order reference),
    // and the checks run BEFORE encrypting so a flood of redeliveries costs one lookup each, not one encryption each.
    private async Task QueueForReplayAsync(Payment payment, ConnectionOwner payee, ProcessLiqPayCallbackCommand command, CancellationToken cancellationToken)
    {
        if (_queuedCallbacks is null || _encryption is null)
        {
            _logger.LogError(
                "LiqPay callback for order {OrderId} (payment {PaymentId}, tenant {TenantId}) could not be queued: no replay queue is configured, so a genuine settlement landing here is not applied.",
                command.OrderId, payment.Id, command.TenantId.Value);
            return;
        }

        var bodyHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(command.Data)));

        if (await _queuedCallbacks.ExistsAsync(command.TenantId, command.OrderId, bodyHash, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "LiqPay callback for order {OrderId} (status {Status}, payment {PaymentId}, tenant {TenantId}) was not queued: this exact body is already in the queue.",
                command.OrderId, command.Status, payment.Id, command.TenantId.Value);
            return;
        }

        var held = await _queuedCallbacks.CountAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (held >= QueuedLiqPayCallback.MaxPerOrderRef)
        {
            // Dropped on purpose, but never silently: past the cap a genuine delivery is indistinguishable from a flood.
            _logger.LogWarning(
                "LiqPay callback for order {OrderId} (status {Status}, payment {PaymentId}, tenant {TenantId}) was not queued: the queue already holds {Held} deliveries for this order (cap {Cap}).",
                command.OrderId, command.Status, payment.Id, command.TenantId.Value, held, QueuedLiqPayCallback.MaxPerOrderRef);
            return;
        }

        var queued = QueuedLiqPayCallback.Received(
            command.TenantId, command.OrderId, payment.Id, bodyHash, _encryption.Encrypt(command.Data, payee), command.Signature, _clock.GetUtcNow());

        var added = await _queuedCallbacks.TryAddAsync(queued, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation(
            "LiqPay callback for order {OrderId} (status {Status}, payment {PaymentId}, tenant {TenantId}) queued for replay (added {Added}).",
            command.OrderId, command.Status, payment.Id, command.TenantId.Value, added);
    }

    private static bool IsLateSuccessAfterFailure(Payment payment, ProcessLiqPayCallbackCommand command) =>
        payment.Status is PaymentStatus.Failed && command.Status is "success" or "sandbox";

    // #5890 — `reversed` on a row that already settled is the provider saying the money went back; the
    // IsSettleable guard above used to swallow it, leaving the order paid after the money had left.
    private static bool IsReversalOfSettled(Payment payment, ProcessLiqPayCallbackCommand command) =>
        command.Status is "reversed"
        && !payment.IsAcceptedByHandOverOnlineCheckout
        && payment.Status is PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed;

    private async Task ApplyPaymentStatusAsync(
        Payment payment, ProcessLiqPayCallbackCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (command.Status is "success" or "sandbox")
        {
            // #5886 — mirrors MonobankInvoiceStatus.Apply's SettledAfterFailure branch: checked BEFORE
            // MarkCompleted, not folded into it, because AFTER THE GRACE LAPSE a Failed row already has consequences
            // (seat release, membership-purchase cancellation) that a plain Completed flip would contradict rather
            // than compensate; inside the grace nothing has been undone and the aggregate completes it (#10908).
            var previous = payment.Status;
            if (payment.Status is PaymentStatus.Failed)
            {
                var failedAt = payment.FailedAt;

                // #10908 — inside the failure grace window nothing the failure implied has been undone, so the success completes the
                // payment and continues down the ordinary path below (voided-order and over-settlement guards included); only after
                // the lapse does it go to RefundOwed.
                if (!payment.MarkCompletedByLiqPayAfterFailure(command.Data, now))
                {
                    _logger.LogWarning(
                        "LiqPay order {OrderId} completed AFTER payment {PaymentId} (order {OrderRef}, tenant {TenantId}) was already marked Failed; moved straight to RefundOwed — the earlier failure is superseded, not reversed. Failed at {FailedAt} with {SupersededFailureCode}.",
                        command.OrderId, payment.Id, payment.OrderId, command.TenantId.Value, payment.FailedAt, payment.FailureCode);
                    payment.RecordCardLastDigits(CardLastDigits.FromLiqPayMask(command.CardMask));
                    return;
                }

                _logger.LogWarning(
                    "LiqPay order {OrderId} completed {SinceFailure} after payment {PaymentId} (order {OrderRef}, tenant {TenantId}) was marked Failed with {FailureCode}; the failure grace window had not elapsed, so the payment is Completed.",
                    command.OrderId, failedAt is null ? null : now - failedAt, payment.Id, payment.OrderId, command.TenantId.Value, payment.FailureCode);
            }
            else
                payment.MarkCompleted(command.Data, now);

            payment.RecordCardLastDigits(CardLastDigits.FromLiqPayMask(command.CardMask));

            // #3699 — the callback can outlive the booking: a cancellation before the callback landed
            // already voided the Order (Order.Void refuses on a settled order, so a void here means
            // nothing had settled it YET). The money this callback just collected is real and owed back,
            // not absorbed — same bookkeeping as PaymentRefundOwedOnBookingCancellationHandler, applied
            // immediately instead of waiting for a cancellation that already happened.
            var order = await _orders.FindAsync(payment.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
            if (order is { IsVoided: true })
                payment.MarkRefundOwed(RefundOwedReason.SettledAfterOrderVoided, now);

            _logger.LogInformation(
                "LiqPay order {OrderId} reported {Status} for payment {PaymentId} (order {OrderRef}, tenant {TenantId}): {PreviousStatus} -> {PaymentStatus}{Voided}.",
                command.OrderId, command.Status, payment.Id, payment.OrderId, command.TenantId.Value, previous, payment.Status,
                order is { IsVoided: true } ? " (its order was already voided: owed back)" : string.Empty);

            // #5889 — after the void check so a voided order keeps its more specific reason (MarkRefundOwed
            // is a no-op on a row already RefundOwed); the mismatch is still logged as an Error either way.
            ProviderReportedAmount.Flag(payment, command.ReportedAmountKopecks, now, _logger, command.OrderId);
        }
        else if (IsReversalOfSettled(payment, command))
        {
            var returned = LiqPayCallbackPayload.TryParse(command.Data, out var reversal) ? reversal.RefundAmountKopecks : null;
            if (payment.IsPartialProviderReturn(returned))
                _logger.LogWarning(
                    "LiqPay reported order {OrderId} reversed after payment {PaymentId} settled, but only {Returned} of {Charged} kopecks went back; the charge is left as it is, not recorded as Refunded.",
                    command.OrderId, payment.Id, returned, payment.AmountKopecks);
            else
            {
                payment.MarkReversedByProvider(command.Data, now, returned);
                _logger.LogWarning(
                    "LiqPay reported order {OrderId} reversed after payment {PaymentId} settled; recorded as Refunded.",
                    command.OrderId, payment.Id);
            }
        }
        else if (command.Status is "failure" or "error" or "reversed")
        {
            var previous = payment.Status;
            payment.MarkFailed(string.IsNullOrWhiteSpace(command.FailureCode) ? "payment.provider_failed" : command.FailureCode, command.Data, now);
            _logger.LogInformation(
                "LiqPay order {OrderId} reported {Status} (errCode {ErrCode}) for payment {PaymentId} (order {OrderRef}, tenant {TenantId}): {PreviousStatus} -> {PaymentStatus}, stored failure code {FailureCode}.",
                command.OrderId, command.Status, command.FailureCode, payment.Id, payment.OrderId, command.TenantId.Value, previous, payment.Status, payment.FailureCode);
        }
        else
            _logger.LogWarning(
                "LiqPay callback for order {OrderId} carried a non-terminal or unrecognised status {Status}; payment left unchanged.",
                command.OrderId, command.Status);
    }

    // sender_card_mask2 format "473118*50" — brand comes from LiqPay's own sender_card_type field
    // (shared CardBrand.FromProviderName), last4 from the mask's trailing digits. Expiry is never
    // available from this callback (see MaskedCardDisplay) — never guessed.
    private static MaskedCardDisplay ParseCardMask(string? cardMask, string? cardBrand)
    {
        var brand = CardBrand.FromProviderName(cardBrand);

        if (string.IsNullOrWhiteSpace(cardMask) || cardMask.Length < 2)
            return new MaskedCardDisplay(brand, string.Empty, null, null);

        return new MaskedCardDisplay(brand, cardMask[^2..], null, null);
    }
}
