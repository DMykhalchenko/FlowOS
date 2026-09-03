// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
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
    private readonly ILogger<ProcessMonobankCallbackHandler> _logger;

    public ProcessMonobankCallbackHandler(
        IPaymentRepository repository, IOrderRepository orders,
        IPaymentProviderCredentialResolver credentials, IMonobankSignatureService signature,
        SaveStoredPaymentMethodHandler saveStoredPaymentMethod, ILogger<ProcessMonobankCallbackHandler> logger)
    {
        _repository = repository;
        _orders = orders;
        _credentials = credentials;
        _signature = signature;
        _saveStoredPaymentMethod = saveStoredPaymentMethod;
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
            return; // Unknown invoice — monobank may send callbacks for invoices from other tools; safe to ignore.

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
                "monobank callback for invoice {InvoiceId} matched a payment whose order {OrderId} was not found; the callback cannot be verified and was ignored.",
                command.InvoiceId, payment.OrderId);
            return;
        }

        // A studio may legally disconnect its provider once nothing is blocking-pending, and monobank's
        // walletData tokenization webhook (or a redelivery) can arrive after that — at which point the
        // resolver refuses with payment.provider_not_connected. Same reasoning as above: unverifiable
        // rather than invalid, and a 500 here would loop the provider forever against a studio that has
        // deliberately left. The saveCard token is lost in that window, which is the narrower bug —
        // tracked separately rather than papered over by verifying against somebody else's key.
        ResolvedProviderCredential credential;
        try
        {
            credential = await _credentials
                .ResolveAsync(order.Payee, PaymentProvider.Monobank, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(
                ex, "monobank callback for invoice {InvoiceId} could not resolve the payee's credential; the callback cannot be verified and was ignored.",
                command.InvoiceId);
            return;
        }

        if (!await _signature.VerifySignatureAsync(
                command.RawBody, command.XSignBase64, credential.PlaintextCredential, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvalidSignature);

        var now = DateTimeOffset.UtcNow;

        // A saveCardData invoice's tokenization webhook can arrive with no payment status of its own —
        // only run the payment state transition when one is actually present, so a wallet-only ping
        // never wrongly marks a still-pending payment as failed.
        var hasPaymentStatus = !string.IsNullOrEmpty(command.Status);
        if (hasPaymentStatus)
        {
            // #3830 — the failure branch is a WHITELIST, not an else. Monobank's invoice webhook fires on
            // every status change, and an intermediate one (a hold placed, an invoice created) is not a
            // refusal; the previous catch-all marked such a payment Failed while its invoice was still
            // live. That was already wrong and merely invisible: nothing consumed MonobankPaymentFailed,
            // so the row simply carried a wrong status. It stops being invisible the moment a subscriber
            // acts on the event — the membership purchase is cancelled and its order voided, and the
            // genuine "success" that follows is then swallowed by MarkCompletedByMonobank's IsSettleable
            // guard, leaving the client charged with nothing to show and no automatic refund anywhere.
            //
            // An unrecognised status therefore leaves the payment UNCHANGED and says so, the same shape
            // #2371 settled on two blocks below for a callback that carries no status at all. Guessing
            // "failed" from an unknown word is the one answer that cannot be walked back.
            // #5052 — `processing` is NOT a settlement. It sits in monobank's invoice-status vocabulary
            // alongside created and hold as an in-flight state, and settling on it hands the client a seat
            // and a membership before the money is confirmed. Should the invoice then resolve to failure,
            // nothing can walk that back: the row is Completed, so IsSettleable is false and the failure
            // branch below returns without touching it — the mirror image of the #3830 trap above.
            //
            // Only a terminal outcome moves the payment. The three known non-terminal states are named
            // explicitly rather than left to the unrecognised-status branch, so that a genuinely unknown
            // word still raises a warning while an ordinary in-flight ping does not.
            if (command.Status is "success")
                payment.MarkCompletedByMonobank(command.RawBody, now);
            else if (command.Status is "failure" or "expired" or "reversed")
                payment.MarkFailedByMonobank(command.FailureCode ?? "monobank.provider_failed", command.RawBody, now);
            else if (command.Status is "created" or "processing" or "hold")
                _logger.LogInformation(
                    "Monobank callback for invoice {InvoiceId} reported non-terminal status {Status}; payment left pending.",
                    command.InvoiceId, command.Status);
            else
                _logger.LogWarning(
                    "Monobank callback for invoice {InvoiceId} carried an unrecognised payment status {Status}; payment left unchanged.",
                    command.InvoiceId, command.Status);
        }

        var isWalletCreation = command.WalletStatus == "created" && !string.IsNullOrWhiteSpace(command.WalletCardToken);
        if (isWalletCreation)
        {
            var display = ParseMaskedPan(command.WalletMaskedPan);
            await _saveStoredPaymentMethod.HandleAsync(
                new SaveStoredPaymentMethodCommand(
                    payment.TenantId, payment.ClientId, PaymentProvider.Monobank,
                    new ProviderToken(command.WalletCardToken!), display),
                cancellationToken).ConfigureAwait(false);
        }

        // An empty Status is legitimate only for a wallet-creation ping. A callback that carries neither
        // a payment status nor a wallet-created event is genuinely unexpected — a malformed payload or a
        // garbled status field — and would otherwise leave the payment silently Pending forever with no
        // trace. Surface it rather than swallow it (#2371).
        if (!hasPaymentStatus && !isWalletCreation)
            _logger.LogWarning(
                "Monobank callback for invoice {InvoiceId} carried neither a payment status nor a wallet-created event (WalletStatus={WalletStatus}); payment left unchanged.",
                command.InvoiceId, command.WalletStatus);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // maskedPan format "444403******1902" — brand from the BIN (shared CardBrand.FromBin), last4 from the
    // trailing digits. Expiry is never available from this webhook (see MaskedCardDisplay) — never guessed.
    private static MaskedCardDisplay ParseMaskedPan(string? maskedPan)
    {
        if (string.IsNullOrWhiteSpace(maskedPan) || maskedPan.Length < 4)
            return new MaskedCardDisplay(CardBrand.Unknown, "0000", null, null);

        return new MaskedCardDisplay(CardBrand.FromBin(maskedPan[0]), maskedPan[^4..], null, null);
    }
}
