// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record AcceptPaymentCommand(TenantId TenantId, PaymentId PaymentId, string Method);

public sealed class AcceptPaymentHandler
{
    private readonly IPaymentRepository _repository;

    public AcceptPaymentHandler(IPaymentRepository repository) => _repository = repository;

    public async Task HandleAsync(AcceptPaymentCommand command, CancellationToken cancellationToken)
    {
        var payment = await _repository.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        payment.Accept(command.Method, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
