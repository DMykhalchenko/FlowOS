// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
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

        // #5064 — unlike a background sweep or a webhook, this is a HOST clicking a button: a lost race
        // against another writer (a webhook settling the row, the expiry sweep presuming it abandoned)
        // means the host is asserting something about a row that changed for a reason they have not seen.
        // Silently reloading and replaying Accept() here would accept a payment the host no longer has
        // full context on — surfaced instead, so the UI can ask them to refresh and look again.
        if (!await _repository.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
    }
}
