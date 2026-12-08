// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Web.Payments;

// #12371 — the outbox retries a failed row after the rows behind it, so a cancellation can be handled before the creation it cancels:
// its reaction finds no order and returns, and the creator then raises the debt. The creator therefore voids what it provisioned for a
// subject that is already cancelled. The order is still provisioned (#3656): with no row, a later caller would invent the debt.
internal static class DebtOfCancelledSubject
{
    // Does not save: the caller's save commits the order and its void together.
    public static async Task VoidIfNothingSettledAsync(
        Order order, string subjectRef, IPaymentRepository payments, string reasonCode, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Repointed by a reschedule (#3443): the order now pays for another booking.
        if (order.CurrentSubjectRef != subjectRef)
            return;

        // Money on it is the cancellation reaction's business, not the creator's.
        var settlements = await payments.GetByOrderAsync(order.Id, order.TenantId, cancellationToken).ConfigureAwait(false);
        if (settlements.Any(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted || p.IsOwedInPart))
            return;

        order.Void(settlements.Select(SettlementLine.From), reasonCode, now);
    }
}
