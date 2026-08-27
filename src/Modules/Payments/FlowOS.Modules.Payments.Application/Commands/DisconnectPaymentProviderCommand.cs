// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// DEC-095/ADR-0019 (#4545) — takes the OWNER, not a tenant: this is the surface where a
// practitioner connects their own rail (DEC-094 rule 6), and a platform actor has no tenant.
public sealed record DisconnectPaymentProviderCommand(ConnectionOwner Owner, PaymentProvider Provider, string? ReasonCode = null);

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
        var connection = await _repository.FindAsync(command.Owner, command.Provider, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.provider_not_connected");

        // INV-PAY-012: disconnecting mid-flight would break signature verification for a callback still
        // in transit (it resolves the credential fresh at verification time) — only matters while
        // Connected; an already-Disconnected row's idempotent no-op needs no guard. Scoped to THIS
        // provider (#4073): a pending payment under a different provider has no dependency on this one's
        // credential and must not block it.
        if (connection.Status == PaymentProviderConnectionStatus.Connected)
        {
            // #4544 — counted by the connection's OWNER (see RotatePaymentProviderCredentialHandler): a
            // practitioner's rail can now have money in flight on it, so the tenant-scoped count that
            // could never see one is no longer the right question.
            // #4601 — scoped to rows that could be carrying money (see
            // RotatePaymentProviderCredentialHandler): a credential the provider has never accepted can
            // only strand attempts it never took.
            var pendingCount = await _payments
                .CountBlockingPendingForPayeeAsync(
                    command.Owner, command.Provider, connection.LastVerifiedAt is not null, cancellationToken)
                .ConfigureAwait(false);
            if (pendingCount > 0)
                throw new InvalidOperationException("payment.provider_disconnect_blocked_pending_payments");
        }

        connection.Disconnect(DateTimeOffset.UtcNow, command.ReasonCode);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
