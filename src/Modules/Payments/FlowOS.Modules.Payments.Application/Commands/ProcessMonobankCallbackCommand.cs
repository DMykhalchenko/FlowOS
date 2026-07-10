using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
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
    private readonly IMonobankSignatureService _signature;
    private readonly SaveStoredPaymentMethodHandler _saveStoredPaymentMethod;
    private readonly ILogger<ProcessMonobankCallbackHandler> _logger;

    public ProcessMonobankCallbackHandler(
        IPaymentRepository repository, IMonobankSignatureService signature,
        SaveStoredPaymentMethodHandler saveStoredPaymentMethod, ILogger<ProcessMonobankCallbackHandler> logger)
    {
        _repository = repository;
        _signature = signature;
        _saveStoredPaymentMethod = saveStoredPaymentMethod;
        _logger = logger;
    }

    public async Task HandleAsync(ProcessMonobankCallbackCommand command, CancellationToken cancellationToken)
    {
        if (!_signature.VerifySignature(command.RawBody, command.XSignBase64))
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvalidSignature);

        var payment = await _repository.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId(command.InvoiceId), cancellationToken).ConfigureAwait(false);
        if (payment is null)
            return; // Unknown invoice — monobank may send callbacks for invoices from other tools; safe to ignore.

        var now = DateTimeOffset.UtcNow;

        // A saveCardData invoice's tokenization webhook can arrive with no payment status of its own —
        // only run the payment state transition when one is actually present, so a wallet-only ping
        // never wrongly marks a still-pending payment as failed.
        var hasPaymentStatus = !string.IsNullOrEmpty(command.Status);
        if (hasPaymentStatus)
        {
            if (command.Status is "success" or "processing")
                payment.MarkCompletedByMonobank(command.RawBody, now);
            else
                payment.MarkFailedByMonobank(command.FailureCode ?? "monobank.provider_failed", command.RawBody, now);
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
