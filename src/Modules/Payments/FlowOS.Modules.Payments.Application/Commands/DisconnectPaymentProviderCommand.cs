// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

public sealed record DisconnectPaymentProviderCommand(TenantId TenantId, PaymentProvider Provider, string? ReasonCode = null);

public sealed class DisconnectPaymentProviderHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    private readonly IPaymentRepository _payments;

    public DisconnectPaymentProviderHandler(IPaymentProviderConnectionRepository repository, IPaymentRepository payments)
    {
        _repository = repository;
        _payments = payments;
    }

    public async Task HandleAsync(DisconnectPaymentProviderCommand command, CancellationToken cancellationToken)
    {
        var connection = await _repository.FindAsync(command.TenantId, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        // INV-PAY-012: disconnecting mid-flight would break signature verification for a callback still
        // in transit (it resolves the credential fresh at verification time) — only matters while
        // Connected; an already-Disconnected row's idempotent no-op needs no guard. Scoped to THIS
        // provider (#4073): a pending payment under a different provider has no dependency on this one's
        // credential and must not block it.
        if (connection.Status == PaymentProviderConnectionStatus.Connected)
        {
            var pendingCount = await _payments.CountByTenantAndProviderAsync(command.TenantId, command.Provider, PaymentStatus.Pending, cancellationToken).ConfigureAwait(false);
            if (pendingCount > 0)
                throw new InvalidOperationException("payment.provider_disconnect_blocked_pending_payments");
        }

        connection.Disconnect(DateTimeOffset.UtcNow, command.ReasonCode);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
