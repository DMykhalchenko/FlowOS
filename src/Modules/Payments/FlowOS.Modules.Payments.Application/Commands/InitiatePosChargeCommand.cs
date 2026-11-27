// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #2872 — the host starts an in-person terminal (NFC POS) charge against an order/booking: creates the Payment
// (Pending) and records its operation handle, after refusing outright unless the tenant's connection for that
// terminal is Connected — the same "capability active only when configured" law the online providers enforce
// (#2870). The order must NOT be fulfilled here — only after the bank confirms (MarkPosChargeCompleted).
//
// #6407 — rail-neutral: the provider is a parameter, and any IN-PERSON provider is accepted (PrivatBank's
// «Термінал», whose operation token token.php issues and the caller passes in; monobank's Tap-to-Phone, whose
// handle FlowOS mints itself — the deeplink id — so the caller passes none and it is the new PaymentId).
//
// #6408 — Supersedes names a live (Pending) attempt the caller has already put to the bank and may replace. It is
// expired HERE, after every refusal and in the same SaveChanges as the new attempt, so a refused start leaves it
// untouched rather than expired-in-memory on the scope for whatever commits next.
public sealed record InitiatePosChargeCommand(
    TenantId TenantId,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    PosOperationToken? Token,
    string? ClientDisplayName = null,
    PaymentProvider Provider = PaymentProvider.PrivatBankTerminal,
    PaymentId? Supersedes = null);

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
        if (command.Provider.IsOnline())
            throw new InvalidOperationException("payment.provider_not_supported");

        // A provider-issued handle (PrivatBank's token.php JWT) cannot be invented here; only a rail whose
        // handle FlowOS mints may arrive without one.
        if (command.Token is null && command.Provider != PaymentProvider.MonobankTerminal)
            throw new ArgumentException("An operation token is required for this terminal.", nameof(command));

        var connection = await _connections
            // #4544 — this one stays the VENUE's, and that is the ruling rather than an omission. A POS
            // terminal is a physical card reader standing at the studio's desk (DEC-094 rule 3: taking
            // money at the studio is the free path, in plastic instead of cash). The money genuinely does
            // arrive in the venue's terminal; what the owner is owed from it is the rent relationship
            // between the two parties (#4547), not a rail this module can re-point.
            .FindAsync(ConnectionOwner.Studio(command.TenantId), command.Provider, cancellationToken)
            .ConfigureAwait(false);

        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw new InvalidOperationException(DomainErrorCodes.Payment.PosProviderNotConnected);

        var order = await _orders
            .EnsureAsync(command.TenantId, ConnectionOwner.Studio(command.TenantId), command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
            .ConfigureAwait(false);

        // #6407 — the #5582 attempt pattern the online rails already use. This used to refuse on ANY row ever
        // recorded under the order ref, so a declined card, a wrong PIN or an abandoned handoff left the order
        // unpayable at the desk for good — and a monobank Tap-to-Phone link cannot be reused at all once it
        // was opened, so every retry there NEEDS a new attempt. Only a LIVE attempt refuses now; a settled
        // order and an over-charge refuse through EnsureChargeable, before anything is written.
        var existingAttempts = await _payments.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        var subjectAttempts = existingAttempts.Where(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, command.OrderId)).ToList();
        var mostRecentAttempt = subjectAttempts.LastOrDefault();
        var superseded = mostRecentAttempt is { Status: PaymentStatus.Pending } && mostRecentAttempt.Id == command.Supersedes
            ? mostRecentAttempt
            : null;
        if (mostRecentAttempt is { Status: PaymentStatus.Pending } && superseded is null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        order.EnsureChargeable(command.AmountKopecks, existingAttempts.Select(SettlementLine.From));

        var providerOrderRef = mostRecentAttempt is null
            ? command.OrderId
            : LiqPayAttemptReference.NumberedRetryRef(command.OrderId, subjectAttempts.Count);

        // A Charge, not Cash: the terminal is a bank-confirmed collection, settled by the bank's answer and
        // not by a human saying the money arrived.
        var payment = Payment.Create(
            command.TenantId,
            order.Id,
            order.PayerFor(command.ClientId),
            providerOrderRef,
            command.AmountKopecks,
            command.Description,
            SettlementKind.Charge,
            command.ClientDisplayName,
            provider: command.Provider);

        payment.InitiatePosCharge(command.Token ?? new PosOperationToken(payment.Id.Value.ToString("D")), DateTimeOffset.UtcNow);

        superseded?.Expire(DateTimeOffset.UtcNow);

        await _payments.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // #4671 — the attempt check above is a READ, so two callers for the same order reference can both
        // pass it and both arrive here; the loser trips uq_payments_tenant_order_id. That holds for a retry too,
        // because its reference is numbered from the recorded attempts rather than random (#6407). It gets the SAME answer
        // the sequential case gives one moment earlier: the two orderings must not be distinguishable to the
        // caller. Same mechanism as #4612's on the monobank rail.
        if (!await _payments.TrySaveChangesAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        return payment.Id;
    }
}
