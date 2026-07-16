using FlowOS.BuildingBlocks.Domain.Tenancy;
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
    private readonly IPaymentProviderConnectionRepository _connections;

    public InitiatePosChargeHandler(IPaymentRepository payments, IPaymentProviderConnectionRepository connections)
    {
        _payments = payments;
        _connections = connections;
    }

    public async Task<PaymentId> HandleAsync(InitiatePosChargeCommand command, CancellationToken cancellationToken)
    {
        var connection = await _connections
            .FindAsync(command.TenantId, PaymentProvider.PrivatBankTerminal, cancellationToken)
            .ConfigureAwait(false);

        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw new InvalidOperationException("payment.pos_provider_not_connected");

        var existing = await _payments
            .FindByOrderIdAsync(command.TenantId, command.OrderId, cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
            throw new InvalidOperationException("payment.order_already_recorded");

        var payment = Payment.Create(
            command.TenantId,
            command.ClientId,
            command.OrderId,
            command.AmountKopecks,
            command.Description,
            command.ClientDisplayName);

        payment.InitiatePosCharge(command.Token, DateTimeOffset.UtcNow);

        await _payments.AddAsync(payment, cancellationToken).ConfigureAwait(false);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return payment.Id;
    }
}
