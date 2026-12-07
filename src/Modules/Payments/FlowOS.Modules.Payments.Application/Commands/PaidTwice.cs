// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #12365 — the ONE place a provider `success` on a hand-accepted checkout is recorded, shared by the monobank callback, its replay and sweep, and the LiqPay callback.
// It saves by itself: the new cash row, the changed online row and the re-pointed refunds are one unit of work, and a lost race detaches all of them.
internal static class PaidTwice
{
    // False only when the money is still unrecorded: a caller holding the only copy of the provider's word (a queued callback) keeps it.
    public static async Task<bool> RecordAsync(
        IPaymentRepository payments, Payment payment, string evidence, DateTimeOffset now, ILogger logger, CancellationToken cancellationToken)
    {
        var current = payment;
        for (var attempt = 0; attempt < 2 && current is { IsAcceptedByHandOverOnlineCheckout: true }; attempt++)
        {
            var rows = await payments.GetByOrderAsync(current.OrderId, current.TenantId, cancellationToken).ConfigureAwait(false);
            var refunds = rows.Where(p => p.RefundOfPaymentId == current.Id).ToList();
            // The cash row is a desk settlement of the same subject, so every reader of its reference still finds the booking, gift or order it paid for.
            var subjectRef = LiqPayAttemptReference.SubjectRefOf(current.ProviderOrderRef);
            var cashRef = LiqPayAttemptReference.DeskRef(subjectRef, rows.Count(p => LiqPayAttemptReference.IsDeskRefUnder(p.ProviderOrderRef, subjectRef)));
            var cash = current.SplitOffHandReceipt(cashRef, evidence, now);
            foreach (var refund in refunds)
                refund.FollowHandReceipt(current.Id, cash.Id);

            await payments.AddAsync(cash, cancellationToken).ConfigureAwait(false);
            if (await payments.TrySaveConcurrentlyAsync([current, cash, .. refunds], cancellationToken).ConfigureAwait(false))
            {
                logger.LogWarning(
                    "Payment {PaymentId} (order {OrderId}, tenant {TenantId}) was accepted by hand and then paid online too: {AmountKopecks} kopecks are owed back; the hand receipt is now payment {CashPaymentId}.",
                    current.Id, current.OrderId, current.TenantId.Value, current.AmountKopecks, cash.Id);
                return true;
            }

            current = await payments.FindAsync(current.Id, current.TenantId, cancellationToken).ConfigureAwait(false);
        }

        if (current is not { IsAcceptedByHandOverOnlineCheckout: true })
            return true;

        logger.LogError(
            "Payment {PaymentId} (order {OrderId}, tenant {TenantId}) was paid online after a manual accept and could not be recorded: the client paid twice.",
            current.Id, current.OrderId, current.TenantId.Value);
        return false;
    }
}
