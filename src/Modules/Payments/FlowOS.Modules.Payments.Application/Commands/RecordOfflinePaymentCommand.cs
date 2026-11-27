// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// Host records that a client paid offline (cash / POS / manual online) for a booking.
// Creates the Payment and immediately marks it Accepted in one step, since the money has
// already been received at the time of recording.
public sealed record RecordOfflinePaymentCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string Method,
    string? ClientDisplayName = null,
    PlatformActorId? ConfirmedBy = null);

public sealed class RecordOfflinePaymentHandler
{
    private readonly IPaymentRepository _repository;
    private readonly OrderProvisioner _orders;
    private readonly ILogger<RecordOfflinePaymentHandler>? _logger;

    public RecordOfflinePaymentHandler(IPaymentRepository repository, OrderProvisioner orders, ILogger<RecordOfflinePaymentHandler>? logger = null)
    {
        _logger = logger;
        _repository = repository;
        _orders = orders;
    }

    public async Task<PaymentId> HandleAsync(RecordOfflinePaymentCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders
            // #4544 — an existing order keeps the payee it was created with, so cash taken for a practitioner's
            // class settles THEIR obligation. The acting party names the payee only when this receipt is the
            // first thing to name the order at all (DEC-094 rule 3 — money at the studio is the free path);
            // against an existing order INV-PAY-040 (#9066) below refuses anyone who is not its payee.
            .EnsureAsync(command.TenantId, command.ActingParty, command.ClientId, command.OrderId, command.AmountKopecks, command.Description, cancellationToken, command.ClientDisplayName)
            .ConfigureAwait(false);

        order.EnsureActedOnBy(command.ActingParty);

        var providerOrderRef = await ProviderOrderRefAsync(command, order, cancellationToken).ConfigureAwait(false);

        var payment = Payment.Create(
            command.TenantId,
            order.Id,
            order.PayerFor(command.ClientId),
            providerOrderRef,
            command.AmountKopecks,
            command.Description,
            SettlementKind.Cash,
            command.ClientDisplayName);

        payment.Accept(command.Method, DateTimeOffset.UtcNow, command.ConfirmedBy);

        await _repository.AddAsync(payment, cancellationToken).ConfigureAwait(false);

        // #4671 — the reference is chosen by a READ, so two callers for the same order can both choose the
        // same one and both arrive here; the loser trips
        // uq_payments_tenant_order_id. Before this it escaped as a DbUpdateException nothing was catching —
        // an unhandled 500 with a stack trace, for what is an ordinary double-tap. It now gets the SAME
        // answer the sequential case gives one moment earlier, which is the point: the two orderings must
        // not be distinguishable to the caller. Same mechanism as #4612's on the monobank rail.
        if (!await _repository.TrySaveChangesAsync(payment, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);

        // #10905 — money taken by hand: who took it (the acting party), how, how much, and under which provider reference.
        _logger?.LogInformation(
            "Offline payment {PaymentId} recorded for order {OrderId} (ref {ProviderOrderRef}, tenant {TenantId}) by {ActingParty}: {Amount} kopecks via {Method}, now {PaymentStatus} (trigger: host action).",
            payment.Id, order.Id, providerOrderRef, command.TenantId.Value, command.ActingParty, command.AmountKopecks, command.Method, payment.Status);

        return payment.Id;
    }

    // DEC-150 (#6396) — the first desk settlement on a subject no row holds keeps the bare subject ref. Past that
    // (an online attempt took it, or an earlier desk settlement did) the rest is taken under a :desk:<n> ref of its
    // own, on the same order — refused while an attempt can still settle, and never above what is still owed.
    private async Task<string> ProviderOrderRefAsync(RecordOfflinePaymentCommand command, Order order, CancellationToken cancellationToken)
    {
        var holder = await _repository
            .FindByProviderOrderRefAsync(command.TenantId, command.OrderId, cancellationToken)
            .ConfigureAwait(false);
        if (holder is null)
            return command.OrderId;

        var settlements = await _repository.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (settlements.Any(p => p.Status is PaymentStatus.Pending && LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, command.OrderId)))
            throw new InvalidOperationException(DomainErrorCodes.Payment.CheckoutStillOpen);

        // A settled order answers as #4671's double tap does: the second tap of a full payment lands here.
        var outstanding = order.OutstandingKopecks(settlements.Select(SettlementLine.From));
        if (outstanding <= 0)
            throw new InvalidOperationException(DomainErrorCodes.Payment.OrderAlreadyRecorded);
        if (command.AmountKopecks > outstanding)
            throw new InvalidOperationException(DomainErrorCodes.Payment.AmountExceedsOutstanding);

        var priorDesk = settlements.Count(p => LiqPayAttemptReference.IsDeskRefUnder(p.ProviderOrderRef, command.OrderId));
        return LiqPayAttemptReference.DeskRef(command.OrderId, priorDesk);
    }
}
