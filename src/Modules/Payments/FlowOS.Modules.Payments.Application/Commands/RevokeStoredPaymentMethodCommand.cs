using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2364/DEC-067 — client-scoped so ownership is a domain-application invariant, not a bypassable
// caller-side pre-check: the caller (Student «Оплата» panel via StudentPaymentMethodsClient) passes its
// own resolved ClientId, and a method whose ClientId differs is StoredMethodNotFound — indistinguishable
// from a missing row, so revoking another client's card in the same tenant is a single-query no-op.
public sealed record RevokeStoredPaymentMethodCommand(StoredPaymentMethodId Id, TenantId TenantId, PaymentClientId ClientId);

public sealed class RevokeStoredPaymentMethodHandler
{
    private readonly IStoredPaymentMethodRepository _repository;

    public RevokeStoredPaymentMethodHandler(IStoredPaymentMethodRepository repository) => _repository = repository;

    public async Task HandleAsync(RevokeStoredPaymentMethodCommand command, CancellationToken cancellationToken)
    {
        var method = await _repository.FindAsync(command.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (method is null || method.ClientId != command.ClientId)
            throw new InvalidOperationException(DomainErrorCodes.Payment.StoredMethodNotFound);

        method.Revoke(DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
