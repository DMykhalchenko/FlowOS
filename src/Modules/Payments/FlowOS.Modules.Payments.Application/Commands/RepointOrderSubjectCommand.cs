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
// that is the only settlement row minted here, and only for money actually held beyond the new price (an
// order that has not yet paid that much simply owes less, nothing is owed BACK — #10905 M12).
//
// #4638 — no ClientId parameter. The handler bills any CreditOwed row under order.ClientId, the order's
// OWN authoritative payer, rather than trust a caller-supplied one: RescheduleClient's only candidate was
// re-deriving a fresh id from the reschedule actor, which could silently rebill the credit under a
// different identity space than the order it corrects, mid-lifecycle. The order already knows who it
// bills; nothing else needs to say it again.
//
// D52-X69 item 4 (#12188, #12298) — every move to a cheaper class returns the difference the way it was paid, a late own move too (owner,
// 07.12). The settled charges are taken newest first, each for what it can give, until the difference is covered; each is marked RefundOwed for THAT
// amount (RefundOwedKopecks), so the ledger's «fully refunded» means the difference returned, not the whole charge. «Online» = a provider
// took the money and nobody marked it by hand; the caller starts the card refund for those, and the rest stay as a «Повернути» row for
// whoever received the money. Only a part no charge can give back is recorded as a credit.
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

// D52-X69a (#12188) — one charge row that now owes part of its amount back because the class moved to a cheaper one.
public sealed record TransferDifferenceOwed(PaymentId PaymentId, long OwedKopecks, bool PaidOnline, ConnectionOwner Payee);

public sealed class RepointOrderSubjectHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly IDiscountCouponRepository _coupons;

    public RepointOrderSubjectHandler(IOrderRepository orders, IPaymentRepository payments, IDiscountCouponRepository coupons)
    {
        _orders = orders;
        _payments = payments;
        _coupons = coupons;
    }

    public async Task<IReadOnlyList<TransferDifferenceOwed>> HandleAsync(RepointOrderSubjectCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders
            .FindBySubjectRefAsync(command.TenantId, command.FromSubjectRef, cancellationToken)
            .ConfigureAwait(false);

        // No order for the old subject — the ordinary case for a booking that never reached checkout, not
        // an error: an order is created by the first settlement attempt, not by the booking.
        if (order is null)
            return [];

        // #12311 — the new booking's confirmation can drain before this runs and provision an order of its own. The lock is the one that
        // provisioning takes (OrderProvisioner.EnsureAsync), so one of the two is first: either it then finds this order, or this finds its.
        try
        {
            await _orders.LockSubjectAsync(command.TenantId, command.ToSubjectRef, cancellationToken).ConfigureAwait(false);
            return await RepointAsync(order, command, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await _orders.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }
    }

    private const string MovedBookingVoidReason = "booking.moved";

    // An order standing for the new booking alone, holding no money, is the same debt twice: it is voided (the merge step does the same with a duplicate's).
    // One that already holds money is left as it is - voiding it would lose the record of that money.
    private async Task VoidSecondOrderAsync(Order order, RepointOrderSubjectCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var second = await _orders.FindBySubjectRefAsync(command.TenantId, command.ToSubjectRef, cancellationToken).ConfigureAwait(false);
        if (second is null || second.Id == order.Id)
            return;

        var rows = await _payments.GetByOrderAsync(second.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (rows.Any(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed))
            return;

        second.Void(rows.Select(SettlementLine.From), MovedBookingVoidReason, now);
    }

    // #8074 — a class booked with a coupon keeps the percent when it moves: the discount belongs to the order, whichever class it stands for.
    private async Task<long> LessTheCouponOfAsync(Order order, long listPriceKopecks, CancellationToken cancellationToken)
    {
        var coupon = await _coupons.FindByOrderAsync(order.TenantId, order.Id, cancellationToken).ConfigureAwait(false);
        return coupon is { IsRedeemed: true } ? coupon.PriceFor(listPriceKopecks) : listPriceKopecks;
    }

    private async Task<IReadOnlyList<TransferDifferenceOwed>> RepointAsync(Order order, RepointOrderSubjectCommand command, CancellationToken cancellationToken)
    {
        var settlements = await _payments
            .GetByOrderAsync(order.Id, command.TenantId, cancellationToken)
            .ConfigureAwait(false);

        var lines = settlements.Select(SettlementLine.From).ToList();

        var now = DateTimeOffset.UtcNow;
        var newAmountDue = command.PriorSubjectListPriceKopecks is { } priorList
            ? Math.Max(0, order.AmountDueKopecks + command.NewAmountDueKopecks - priorList)
            : await LessTheCouponOfAsync(order, command.NewAmountDueKopecks, cancellationToken).ConfigureAwait(false);
        var owed = new List<TransferDifferenceOwed>();
        await VoidSecondOrderAsync(order, command, now, cancellationToken).ConfigureAwait(false);
        var result = order.RepointSubject(command.ToSubjectRef, newAmountDue, command.NewDescription, now);

        // A cheaper class: whatever the studio is holding beyond the NEW price is money it now owes back, and it must be recorded rather than absorbed.
        // That is the money received (CreditOwed rows never count towards it, so the figure is the same before and after a credit is minted) minus the
        // new price, minus the credit an earlier move already recorded for the same money — #10905 (audit M12): it used to be minted only when the
        // order had been FULLY settled before the move, so a partly paid order moved below what had already been paid was over-settled with no credit and
        // no alert. An unsettled order moving to a cheaper class still owes less and is owed nothing back: nothing was received beyond the new price.
        if (result.DeltaKopecks < 0)
        {
            var heldBeyondPrice = -order.OutstandingKopecks(lines);
            var alreadyCredited = settlements
                .Where(p => p.Kind is SettlementKind.CreditOwed && p.Status is PaymentStatus.Accepted or PaymentStatus.Completed)
                .Sum(p => p.AmountKopecks);
            // #12298 — money an earlier move already marked to go back is still counted as held until it is returned.
            var alreadyOwedBack = settlements
                .Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash && p.Status is PaymentStatus.RefundOwed)
                .Sum(p => p.RefundDueKopecks - RefundLedger.AlreadyRefunded(p, settlements));
            var credited = heldBeyondPrice - alreadyCredited - alreadyOwedBack;

            if (credited > 0)
            {
                var toCover = credited;
                foreach (var charge in settlements
                    .Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash && (p.Status is PaymentStatus.Completed or PaymentStatus.Accepted || p.IsOwedInPart))
                    .OrderByDescending(p => p.CompletedAt ?? p.AcceptedAt ?? p.CreatedAt))
                {
                    if (toCover <= 0)
                        break;

                    // What this charge can still give is its amount minus what has already gone back, and the row's owed figure counts what went back too:
                    // the ledger measures «fully refunded» against it from the first kopeck ever returned.
                    var promised = charge.IsOwedInPart ? charge.RefundDueKopecks : RefundLedger.AlreadyRefunded(charge, settlements);
                    var capacity = charge.AmountKopecks - promised;
                    if (capacity <= 0)
                        continue;

                    var give = Math.Min(toCover, capacity);
                    var due = promised + give;
                    charge.MarkRefundOwed(RefundOwedReason.TransferDifference, now, due < charge.AmountKopecks ? due : null);
                    owed.Add(new TransferDifferenceOwed(charge.Id, give, charge.Provider is not null && charge.AcceptedMethod is null, order.Payee));
                    toCover -= give;
                }

                if (toCover > 0)
                {
                    await AddCreditAsync(toCover).ConfigureAwait(false);
                }
            }

            async Task AddCreditAsync(long amount)
            {
                var credit = Payment.Create(
                    command.TenantId,
                    order.Id,
                    order.ClientId,
                    command.ToSubjectRef,
                    amount,
                    $"{command.NewDescription} — credit owed from reschedule",
                    SettlementKind.CreditOwed);

                credit.Accept("reschedule-credit", now);
                await _payments.AddAsync(credit, cancellationToken).ConfigureAwait(false);
            }
        }

        // IOrderRepository and IPaymentRepository share one PaymentsDbContext (see OrderRepository /
        // PaymentRepository) — one SaveChangesAsync commits both the repoint and the credit row together.
        await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return owed;
    }
}
