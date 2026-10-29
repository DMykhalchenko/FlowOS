// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// ADR-0017 / DEC-070 step 2 — the subject an order stands for has moved (a rescheduled booking is a new
// booking id). The order does not move: it appends the new reference and keeps the trail.
//
// #3447 — the new subject's own price/description travel with the repoint, because the order must never
// keep reading as settled against a price that no longer applies. A move UP needs nothing further here:
// the restated AmountDueKopecks reopens the Pay key on its own (OutstandingKopecks/CanOpenCheckout). A
// move DOWN records the overpayment as an explicit CreditOwed line rather than absorbing it in silence —
// that is the only settlement row minted here, and only when the order was actually settled before the
// repoint (an unsettled order moving to a cheaper class simply owes less, nothing is owed BACK).
//
// #4638 — no ClientId parameter. The handler bills any CreditOwed row under order.ClientId, the order's
// OWN authoritative payer, rather than trust a caller-supplied one: RescheduleClient's only candidate was
// re-deriving a fresh id from the reschedule actor, which could silently rebill the credit under a
// different identity space than the order it corrects, mid-lifecycle. The order already knows who it
// bills; nothing else needs to say it again.
//
// #9044 — a booking sold on special terms (a discounted trial) keeps them through a move. The caller says the
// LIST price the order's old subject had (PriorSubjectListPriceKopecks); the order then moves by the DIFFERENCE
// of the two list prices instead of being restated to the new list price, so a move to a class at the same
// price owes the same amount and only a class at another price changes it. Null keeps the restate-to-list
// behaviour every other caller relies on.
public sealed record RepointOrderSubjectCommand(
    TenantId TenantId, string FromSubjectRef, string ToSubjectRef,
    long NewAmountDueKopecks, string NewDescription,
    long? PriorSubjectListPriceKopecks = null);

public sealed class RepointOrderSubjectHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;

    public RepointOrderSubjectHandler(IOrderRepository orders, IPaymentRepository payments)
    {
        _orders = orders;
        _payments = payments;
    }

    public async Task HandleAsync(RepointOrderSubjectCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders
            .FindBySubjectRefAsync(command.TenantId, command.FromSubjectRef, cancellationToken)
            .ConfigureAwait(false);

        // No order for the old subject — the ordinary case for a booking that never reached checkout, not
        // an error: an order is created by the first settlement attempt, not by the booking.
        if (order is null)
            return;

        var settlements = await _payments
            .GetByOrderAsync(order.Id, command.TenantId, cancellationToken)
            .ConfigureAwait(false);

        var lines = settlements.Select(SettlementLine.From).ToList();
        var wasSettled = order.IsSettled(lines);

        var now = DateTimeOffset.UtcNow;
        var newAmountDue = command.PriorSubjectListPriceKopecks is { } priorList
            ? Math.Max(0, order.AmountDueKopecks + command.NewAmountDueKopecks - priorList)
            : command.NewAmountDueKopecks;
        var result = order.RepointSubject(command.ToSubjectRef, newAmountDue, command.NewDescription, now);

        // A cheaper class after the order was already settled: the drop is money the studio is holding
        // for a class the student no longer owes the full amount for. Record it — an unsettled order
        // moving to a cheaper class simply owes less, nothing is owed back.
        if (wasSettled && result.DeltaKopecks < 0)
        {
            var credit = Payment.Create(
                command.TenantId,
                order.Id,
                order.ClientId,
                command.ToSubjectRef,
                -result.DeltaKopecks,
                $"{command.NewDescription} — credit owed from reschedule",
                SettlementKind.CreditOwed);

            credit.Accept("reschedule-credit", now);
            await _payments.AddAsync(credit, cancellationToken).ConfigureAwait(false);
        }

        // IOrderRepository and IPaymentRepository share one PaymentsDbContext (see OrderRepository /
        // PaymentRepository) — one SaveChangesAsync commits both the repoint and the credit row together.
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
