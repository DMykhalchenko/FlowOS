// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Web.Payments;

// #10905 (audit M9/M10) — the five outbox handlers that record «this settled payment is owed back» all committed the row with
// TrySaveConcurrentlyAsync and, on a lost race, logged Information and returned. The outbox marks a handler that returns as
// delivered, so nothing redelivered: the obligation was lost when the winner was a writer that did not itself record it (a
// webhook, a sweep, a host action on the same row), and the action item and the host alert that hang off PaymentRefundOwed never
// existed. The caller's own row also kept showing RefundOwed in memory, so the automatic refund that follows a class cancellation
// ran against a row that was still Completed in the database and logged that it «stays RefundOwed for the host».
//
// A lost race is reloaded and judged: still settled → mark it again once; already RefundOwed or Refunded → the obligation is
// recorded (or paid), nothing to add; anything else → left alone and said so at Warning. A second lost race throws, so the
// outbox redelivers the message (it retries a failing handler) instead of dropping it.
internal static class RefundOwedWriter
{
    /// <returns>The row as it now stands RefundOwed in the store, or null when it is not (already paid out, or moved elsewhere).</returns>
    public static async Task<Payment?> MarkAsync(
        IPaymentRepository payments, Payment payment, string reason, DateTimeOffset at, ILogger logger, CancellationToken cancellationToken)
    {
        payment.MarkRefundOwed(reason, at);

        if (await payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
            return payment;

        var current = await payments.FindAsync(payment.Id, payment.TenantId, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            logger.LogWarning(
                "Payment {PaymentId} (tenant {TenantId}) was gone when its RefundOwed write lost a concurrency race; nothing recorded.",
                payment.Id, payment.TenantId.Value);
            return null;
        }

        switch (current.Status)
        {
            case PaymentStatus.RefundOwed when !current.IsWidenedBy(reason):
                logger.LogInformation(
                    "Payment {PaymentId} (tenant {TenantId}) was already RefundOwed when the {Reason} write lost its race; the obligation is recorded.",
                    current.Id, current.TenantId.Value, reason);
                return current;

            case PaymentStatus.Refunded:
                logger.LogInformation(
                    "Payment {PaymentId} (tenant {TenantId}) was already Refunded when the {Reason} write lost its race; nothing is owed.",
                    current.Id, current.TenantId.Value, reason);
                return null;

            case PaymentStatus.Completed or PaymentStatus.Accepted:
            case PaymentStatus.RefundOwed:
                current.MarkRefundOwed(reason, at);
                if (await payments.TrySaveConcurrentlyAsync(current, cancellationToken).ConfigureAwait(false))
                {
                    logger.LogInformation(
                        "Payment {PaymentId} (tenant {TenantId}) marked RefundOwed ({Reason}) on the retry after a lost concurrency race.",
                        current.Id, current.TenantId.Value, reason);
                    return current;
                }

                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);

            default:
                logger.LogWarning(
                    "Payment {PaymentId} (tenant {TenantId}) is {Status} after its {Reason} RefundOwed write lost a concurrency race; left as it is.",
                    current.Id, current.TenantId.Value, current.Status, reason);
                return null;
        }
    }
}
