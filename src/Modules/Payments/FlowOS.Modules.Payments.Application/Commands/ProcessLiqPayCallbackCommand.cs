using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;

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
    string? CardBrand = null);

public sealed class ProcessLiqPayCallbackHandler
{
    private readonly IPaymentRepository _repository;
    private readonly ILiqPaySignatureService _signatureService;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;
    private readonly SaveStoredPaymentMethodHandler _saveStoredPaymentMethod;

    public ProcessLiqPayCallbackHandler(
        IPaymentRepository repository, ILiqPaySignatureService signatureService,
        IPaymentProviderCredentialResolver credentialResolver, SaveStoredPaymentMethodHandler saveStoredPaymentMethod)
    {
        _repository = repository;
        _signatureService = signatureService;
        _credentialResolver = credentialResolver;
        _saveStoredPaymentMethod = saveStoredPaymentMethod;
    }

    public async Task<PaymentDto> HandleAsync(ProcessLiqPayCallbackCommand command, CancellationToken cancellationToken)
    {
        var credential = await _credentialResolver.ResolveAsync(command.TenantId, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (!_signatureService.VerifySignature(command.Data, command.Signature, credential.PlaintextCredential))
            throw new InvalidOperationException("payment.invalid_signature");

        var payment = await _repository.FindByOrderIdAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        // Idempotency: if already processed, return current state without re-applying.
        if (payment.Status != Domain.Aggregates.PaymentStatus.Pending)
            return PaymentDto.From(payment);

        var now = DateTimeOffset.UtcNow;
        if (command.Status is "success" or "sandbox")
            payment.MarkCompleted(command.Data, now);
        else
            payment.MarkFailed(command.FailureCode ?? "payment.provider_failed", command.Data, now);

        if (command.Status is "success" or "sandbox" && !string.IsNullOrWhiteSpace(command.CardToken))
        {
            var display = ParseCardMask(command.CardMask, command.CardBrand);
            await _saveStoredPaymentMethod.HandleAsync(
                new SaveStoredPaymentMethodCommand(
                    command.TenantId, payment.ClientId, PaymentProvider.LiqPay,
                    new ProviderToken(command.CardToken), display),
                cancellationToken).ConfigureAwait(false);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return PaymentDto.From(payment);
    }

    // sender_card_mask2 format "473118*50" — brand comes from LiqPay's own sender_card_type field
    // (visa/mastercard), last4 from the mask's trailing digits. Expiry is never available from this
    // callback (see MaskedCardDisplay) — never guessed.
    private static MaskedCardDisplay ParseCardMask(string? cardMask, string? cardBrand)
    {
        var brand = cardBrand?.Trim() switch
        {
            "visa" => "Visa",
            "mc" or "mastercard" => "Mastercard",
            _ => "Unknown",
        };

        if (string.IsNullOrWhiteSpace(cardMask) || cardMask.Length < 2)
            return new MaskedCardDisplay(brand, "0000", null, null);

        return new MaskedCardDisplay(brand, cardMask[^2..], null, null);
    }
}
