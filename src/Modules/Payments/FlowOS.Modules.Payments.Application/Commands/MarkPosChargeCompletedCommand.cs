// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2872 — check.php confirmed the in-person charge; record the bank reference and settle the Payment.
// Idempotent at the aggregate (a repeated poll on an already-settled charge is a no-op).
public sealed record MarkPosChargeCompletedCommand(TenantId TenantId, PaymentId PaymentId, string BankReference);

public sealed class MarkPosChargeCompletedHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IPaymentProviderConnectionRepository _connections;

    public MarkPosChargeCompletedHandler(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections)
    {
        _payments = payments;
        _connections = connections;
    }

    public async Task HandleAsync(MarkPosChargeCompletedCommand command, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("payment.not_found");

        var now = DateTimeOffset.UtcNow;

        // #4606 — a confirmed charge is the bank answering check.php against the tenant's own clid and
        // signing key, so PrivatBank demonstrably holds and accepts this connection's credential: exactly
        // what earns LastVerifiedAt (#3388), and until now nothing on this rail could ever stamp it.
        // Deliberately NOT extended to MarkPosChargeFailed: a failure code is also what a REJECTED
        // credential returns, so it proves the opposite of what the stamp claims.
        // The owner is the VENUE's (#4544) — the same connection InitiatePosCharge required to be
        // Connected before the terminal handoff started, because the reader stands at the studio's desk.
        var connection = await _connections
            .FindAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.PrivatBankTerminal, cancellationToken)
            .ConfigureAwait(false);

        // Stamped AFTER the transition, not before: MarkPosChargeCompleted still throws on a blank bank
        // reference or a payment that never initiated a POS charge, and both repositories share one scoped
        // PaymentsDbContext — so a stamp written first survives the throw as a tracked dirty entity and
        // commits on whatever SaveChanges runs next in the circuit, recording a credential as
        // provider-verified on the exact path where the provider result was unusable. Still stamped when
        // the transition is an idempotent no-op: a repeat check.php result is fresh proof the credential
        // works, the same reading ProcessLiqPayCallbackCommand takes.
        payment.MarkPosChargeCompleted(command.BankReference, now);

        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
            connection.MarkVerified(now);

        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
