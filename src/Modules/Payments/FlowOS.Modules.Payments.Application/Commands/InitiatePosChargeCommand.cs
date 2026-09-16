// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2872 — the host starts an in-person PrivatBank «Термінал» (NFC POS) charge against an order/booking.
// The Web-layer client has already obtained the operation token from token.php; this creates the Payment
// (Pending) and records the token, after refusing outright unless the tenant's PrivatBank Terminal
// connection is Connected — the same "capability active only when configured" law the online providers
// enforce (#2870). The order must NOT be fulfilled here — only after check.php confirms
// (MarkPosChargeCompleted).
public sealed record InitiatePosChargeCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    PosOperationToken Token,
    string? ClientDisplayName = null);

public sealed class InitiatePosChargeHandler
{
    private readonly IPaymentRepository _payments;
    private readonly OrderProvisioner _orders;
    private readonly IPaymentProviderConnectionRepository _connections;

    public InitiatePosChargeHandler(
        IPaymentRepository payments, OrderProvisioner orders, IPaymentProviderConnectionRepository connections)
    {
        _payments = payments;
        _orders = orders;
        _connections = connections;
    }

    public async Task<PaymentId> HandleAsync(InitiatePosChargeCommand command, CancellationToken cancellationToken)
    {
        var connection = await _connections
            // #4544 — this one stays the VENUE's, and that is the ruling rather than an omission. A POS
            // terminal is a physical card reader standing at the studio's desk (DEC-094 rule 3: taking
            // money at the studio is the free path, in plastic instead of cash). The money genuinely does
            // arrive in the venue's terminal; what the owner is owed from it is the rent relationship
            // between the two parties (#4547), not a rail this module can re-point.
            .FindAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.PrivatBankTerminal, cancellationToken)
            .ConfigureAwait(false);

        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw new InvalidOperationException("payment.pos_provider_not_connected");

        var existing = await _payments
            .FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        var order = await _orders
            .EnsureAsync(command.TenantId, ConnectionOwner.Studio(command.TenantId), command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
            .ConfigureAwait(false);

        // A Charge, not Cash: the terminal is a bank-confirmed collection, settled by check.php and not by
        // a human saying the money arrived.
        var payment = Payment.Create(
            command.TenantId,
            order.Id,
            command.ClientId,
            command.OrderId,
            command.AmountKopecks,
            command.Description,
            SettlementKind.Charge,
            command.ClientDisplayName,
            provider: PaymentProvider.PrivatBankTerminal);

        payment.InitiatePosCharge(command.Token, DateTimeOffset.UtcNow);

        await _payments.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // #4671 — the existence check at the top of this handler is a READ, so two callers for the same
        // order reference can both pass it and both arrive here; the loser trips
        // uq_payments_tenant_order_id. Before this it escaped as a DbUpdateException nothing was catching —
        // an unhandled 500 with a stack trace, for what is an ordinary double-tap. It now gets the SAME
        // answer the sequential case gives one moment earlier, which is the point: the two orderings must
        // not be distinguishable to the caller. Same mechanism as #4612's on the monobank rail.
        if (!await _payments.TrySaveChangesAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        return payment.Id;
    }
}
