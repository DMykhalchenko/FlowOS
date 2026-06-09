using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record ProcessMonobankCallbackCommand(
    string InvoiceId,
    string Status,
    string? FailureCode,
    string RawBody,
    string XSignBase64);

public sealed class ProcessMonobankCallbackHandler
{
    private readonly IPaymentRepository _repository;
    private readonly IMonobankSignatureService _signature;

    public ProcessMonobankCallbackHandler(IPaymentRepository repository, IMonobankSignatureService signature)
    {
        _repository = repository;
        _signature = signature;
    }

    public async Task HandleAsync(ProcessMonobankCallbackCommand command, CancellationToken cancellationToken)
    {
        if (!_signature.VerifySignature(command.RawBody, command.XSignBase64))
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvalidSignature);

        var payment = await _repository.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId(command.InvoiceId), cancellationToken).ConfigureAwait(false);
        if (payment is null)
            return; // Unknown invoice — monobank may send callbacks for invoices from other tools; safe to ignore.

        var now = DateTimeOffset.UtcNow;
        if (command.Status is "success" or "processing")
            payment.MarkCompletedByMonobank(command.RawBody, now);
        else
            payment.MarkFailedByMonobank(command.FailureCode ?? "monobank.provider_failed", command.RawBody, now);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
