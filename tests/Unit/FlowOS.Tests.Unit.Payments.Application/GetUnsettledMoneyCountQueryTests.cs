// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5952 — the «Оплати» badge counts everything in this module's ledger that still asks a human for
// something: payments in flight or owed back, orders still owed on, orders collected twice. Before this,
// it counted payments alone, so a studio owed ten debts and holding no attempt saw a BARE cell while ten
// rows inside demanded a move.
//
// Both fakes answer from their own stores — the payment one by status, the order one through the
// aggregate's own `OutstandingKopecks` — so this test can actually fail. A fake returning 0 would pass
// with every predicate deleted.
public sealed class GetUnsettledMoneyCountQueryTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly ConnectionOwner Payee = ConnectionOwner.Studio(Tenant);

    [Fact]
    public async Task Count_TakesPaymentsDebtsAndCredits_AsOneNumber()
    {
        var payments = new SeedablePaymentRepository();
        var orders = new SeedableOrderRepository();

        // Two payments still asking for a move: one attempt in flight, one refund owed back by hand.
        payments.Seed(Pending("order-pending"));

        var owed = Pending("order-owed");
        owed.MarkCompleted("{}", DateTimeOffset.UtcNow);
        owed.MarkRefundOwed(RefundOwedReason.BookingCancelled, DateTimeOffset.UtcNow);
        payments.Seed(owed);

        // Settled — the history half of the cell, counted by nobody.
        var settled = Pending("order-settled");
        settled.Accept("cash", DateTimeOffset.UtcNow);
        payments.Seed(settled);

        // A DEBT: an order nobody has settled at all.
        orders.Seed(Order.Create(Tenant, Payee, Client(), "subject:debt", 90_000, "Хатха-йога", DateTimeOffset.UtcNow));

        // A CREDIT: collected twice for one order.
        var overSettled = Order.Create(Tenant, Payee, Client(), "subject:credit", 50_000, "Хатха-йога", DateTimeOffset.UtcNow);
        orders.Seed(overSettled);
        orders.SeedSettlement(Landed(overSettled, 50_000));
        orders.SeedSettlement(Landed(overSettled, 50_000));

        // NOT counted, and this is the subtle one (#3638): an order whose settlement is already running
        // is dropped from the debt list, because the Pending payment IS the row the operator acts on —
        // and that payment is already counted above. One obligation, one number.
        var beingSettled = Order.Create(Tenant, Payee, Client(), "subject:in-flight", 70_000, "Хатха-йога", DateTimeOffset.UtcNow);
        orders.Seed(beingSettled);
        orders.SeedSettlement(InFlight(beingSettled, 70_000));

        var handler = new GetUnsettledMoneyCountQueryHandler(payments, orders);

        // 2 payments + 1 debt + 1 credit. The settled payment and the in-flight order are both absent.
        Assert.Equal(4, await handler.HandleAsync(new GetUnsettledMoneyCountQuery(Tenant), CancellationToken.None));

        // Another studio's ledger is not this studio's — the control that separates "this tenant" from "any".
        Assert.Equal(0, await handler.HandleAsync(new GetUnsettledMoneyCountQuery(TenantId.New()), CancellationToken.None));
    }

    [Fact]
    public async Task AVoidedOrder_IsNotADebt()
    {
        var orders = new SeedableOrderRepository();
        var voided = Order.Create(Tenant, Payee, Client(), "subject:voided", 90_000, "Хатха-йога", DateTimeOffset.UtcNow);
        voided.Void([], "order.cancelled", DateTimeOffset.UtcNow);
        orders.Seed(voided);

        var handler = new GetUnsettledMoneyCountQueryHandler(new SeedablePaymentRepository(), orders);

        // Voiding IS the statement that nothing is owed — the aggregate reads a voided order's balance as
        // zero regardless of its amount, and the badge must not resurrect it as a phantom debt.
        Assert.Equal(0, await handler.HandleAsync(new GetUnsettledMoneyCountQuery(Tenant), CancellationToken.None));
    }

    private static PaymentClientId Client() => PaymentClientId.ForCrmClient(Guid.NewGuid());

    private static Payment Pending(string providerOrderRef)
        => Payment.Create(Tenant, OrderId.New(), Client(), providerOrderRef, 50_000, "Хатха-йога");

    private static Payment Landed(Order order, long kopecks)
    {
        var payment = Payment.Create(Tenant, order.Id, order.ClientId, $"ref-{Guid.NewGuid():N}", kopecks, "Хатха-йога");
        payment.MarkCompleted("{}", DateTimeOffset.UtcNow);
        return payment;
    }

    private static Payment InFlight(Order order, long kopecks)
        => Payment.Create(Tenant, order.Id, order.ClientId, $"ref-{Guid.NewGuid():N}", kopecks, "Хатха-йога");
}
