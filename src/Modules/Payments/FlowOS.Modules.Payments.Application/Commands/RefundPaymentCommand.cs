using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record RefundPaymentCommand(TenantId TenantId, PaymentId PaymentId, string Reason);

public sealed class RefundPaymentHandler
{
    private readonly IPaymentRepository _repository;

    public RefundPaymentHandler(IPaymentRepository repository) => _repository = repository;

    public async Task HandleAsync(RefundPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await _repository.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        payment.MarkRefunded(command.Reason, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
