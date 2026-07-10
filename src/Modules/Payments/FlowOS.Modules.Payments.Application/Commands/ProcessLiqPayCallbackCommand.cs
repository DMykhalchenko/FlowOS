using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record ProcessLiqPayCallbackCommand(
    TenantId TenantId,
    string Data,
    string Signature,
    string OrderId,
    string Status,
    string? FailureCode);

public sealed class ProcessLiqPayCallbackHandler
{
    private readonly IPaymentRepository _repository;
    private readonly ILiqPaySignatureService _signatureService;
    private readonly IPaymentProviderCredentialResolver _credentialResolver;

    public ProcessLiqPayCallbackHandler(
        IPaymentRepository repository, ILiqPaySignatureService signatureService, IPaymentProviderCredentialResolver credentialResolver)
    {
        _repository = repository;
        _signatureService = signatureService;
        _credentialResolver = credentialResolver;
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

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return PaymentDto.From(payment);
    }
}
