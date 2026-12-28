// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #10937 layer 7 (owner 22.11, boards RefundUnconfirmed / DeskRefundUnconfirmed) — the host looked in the provider's cabinet and chose: «Повернення пройшло» (`RefundMade`) records the refund as made,
// the charge becomes Refunded once the ledger shows nothing left; «Не пройшло» fails the attempt and the charge stays RefundOwed, so the usual «Повернути» is available again. The choice is kept as
// who (`ActorId` on the attempt), when (its final time) and which key (its final status and, for «Не пройшло», its failure code); no reason is asked.
public sealed record ResolveUnconfirmedRefundCommand(TenantId TenantId, ConnectionOwner ActingParty, PaymentId AttemptId, bool RefundMade, string ActorId);

public sealed class ResolveUnconfirmedRefundHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _clock;
    private readonly ILogger<ResolveUnconfirmedRefundHandler> _logger;

    public ResolveUnconfirmedRefundHandler(IPaymentRepository payments, IOrderRepository orders, TimeProvider clock, ILogger<ResolveUnconfirmedRefundHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _clock = clock;
        _logger = logger;
    }

    public async Task HandleAsync(ResolveUnconfirmedRefundCommand command, CancellationToken cancellationToken)
    {
        var attempt = await _payments.FindAsync(command.AttemptId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);
        var original = await _payments.FindAsync(attempt.RefundOfPaymentId ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound), command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);

        // INV-PAY-040 (#12064) — the refund went out through the payee's rail, so only the payee says whether it was made; checked before either row moves.
        var order = await _orders.FindAsync(attempt.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.OrderNotFound);
        order.EnsureActedOnBy(command.ActingParty);

        var now = _clock.GetUtcNow();

        long? overRefundedKopecks = null;

        if (command.RefundMade)
        {
            var settlements = await _payments.GetByOrderAsync(attempt.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
            var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements.Where(p => p.Id != attempt.Id));

            attempt.ConfirmUnconfirmedRefundByHost(command.ActorId, now);

            if (alreadyRefunded + attempt.AmountKopecks > original.ReceivedKopecks)
                overRefundedKopecks = alreadyRefunded + attempt.AmountKopecks;

            // DEC-069-A ruling #1, as SettleRefundHandler and the terminal confirmation: the charge stays RefundOwed until the ledger, recomputed with THIS attempt included, shows nothing left.
            if (alreadyRefunded + attempt.AmountKopecks >= original.RefundDueKopecks && original.Status is not PaymentStatus.Refunded)
                original.MarkRefunded(attempt.Description, now);
        }
        else
        {
            attempt.RejectUnconfirmedRefundByHost(command.ActorId, now);
        }

        // One writer at a time is the rule for a decision a person made: a lost race means the sweep or a webhook moved the row first, and the host is told to look again rather than overwrite it.
        if (!await _payments.TrySaveConcurrentlyAsync([attempt, original], cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);

        // #12415 — the host's word stands, but money past the charge itself has no row to be owed on: it is logged for a person to look at.
        if (overRefundedKopecks is { } refunded)
            _logger.LogError(
                "Refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) takes the refunds of the charge to {RefundedKopecks}, more than the {ChargedKopecks} received.",
                attempt.Id, original.Id, attempt.OrderId, command.TenantId.Value, refunded, original.ReceivedKopecks);

        _logger.LogInformation(
            "Unconfirmed refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) resolved by the host {Actor}: {Choice}; attempt {AttemptStatus}, original {OriginalStatus}.",
            attempt.Id, original.Id, attempt.OrderId, command.TenantId.Value, command.ActorId, command.RefundMade ? "refund made" : "refund not made", attempt.Status, original.Status);
    }
}
