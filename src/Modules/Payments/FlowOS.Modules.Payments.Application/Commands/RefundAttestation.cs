// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Commands;

// #12298 — a host's own word that money went back. For a whole charge the charge row itself is the record (it becomes Refunded). For a part of it (the difference of a move to a
// cheaper class) the charge stays paid, so the part is written as its own Refund row; without it the ledger would still count the money as held.
internal static class RefundAttestation
{
    public static async Task AttestAsync(
        IPaymentRepository payments, Payment original, IReadOnlyList<Payment> settlements,
        string reason, string actorId, string reference, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var part = original.IsOwedInPart ? original.RefundDueKopecks - RefundLedger.AlreadyRefunded(original, settlements) : 0;
        original.MarkRefundedManually(reason, actorId, reference, now);
        if (part > 0)
        {
            await payments.AddAsync(
                Payment.CreateRecordedRefund(original.TenantId, original.OrderId, original, part, $"{original.ProviderOrderRef}:refund:{Guid.NewGuid():N}", reason, actorId, now),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
