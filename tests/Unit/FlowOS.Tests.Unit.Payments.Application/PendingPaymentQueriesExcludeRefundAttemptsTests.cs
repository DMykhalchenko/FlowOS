// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5084 — a refund attempt is Pending by construction (CreateRefundAttempt writes the row before the
// provider call, so the DB constraint can close the TOCTOU window), so it arrived in payment lists as a
// row awaiting acceptance — amount, method chooser and a «Прийняти» key — and accepting one recorded
// money RECEIVED on the row that exists to send money OUT.
//
// BOTH queries are covered, and the second one is the one that mattered: GetTenantPaymentsInWindowQuery
// is what the «Оплати» cell actually calls. GetPendingPaymentsForHostQuery only sounds like it — its
// caller has no production call site — and the first version of this fix went there on the strength of
// the name. Kept as a test because the name is the trap: whoever wires that query to a surface later
// inherits the bug otherwise.
public sealed class PendingPaymentQueriesExcludeRefundAttemptsTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static Payment RefundOwedCharge(OrderId order)
    {
        var charge = Payment.Create(Tenant, order, Client, $"order-{Guid.NewGuid():N}", 10000, "Class",
            provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", Now);
        charge.MarkRefundOwed("booking.cancelled", Now);
        return charge;
    }

    [Fact]
    public async Task APendingRefundAttempt_IsNotOfferedToTheHostAsAPayment()
    {
        var order = OrderId.New();
        var repository = new SeedablePaymentRepository();

        // The control lives in the same test on purpose: a filter that returned nothing at all would
        // satisfy the refund assertion and break the product, and only the charge row catches that.
        var pendingCharge = Payment.Create(Tenant, order, Client, $"order-{Guid.NewGuid():N}", 5000, "Class",
            provider: PaymentProvider.LiqPay);
        repository.Seed(pendingCharge);

        var attempt = Payment.CreateRefundAttempt(Tenant, order, RefundOwedCharge(order), 10000,
            $"refund-{Guid.NewGuid():N}", "host_settled", Now);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        repository.Seed(attempt);

        var result = await new GetPendingPaymentsForHostQueryHandler(repository)
            .HandleAsync(new GetPendingPaymentsForHostQuery(Tenant), CancellationToken.None);

        Assert.Equal([pendingCharge.Id.Value], result.Select(p => p.Id).ToArray());
    }

    // The one the «Оплати» cell actually calls (PaymentsFeedSource -> IHostPaymentClient.GetInWindowAsync).
    // Same control in the same test: a filter that returned nothing would satisfy the refund assertion and
    // empty the cell, and only the charge row catches that.
    [Fact]
    public async Task TheFeedCellsOwnQuery_DoesNotReturnRefundAttempts()
    {
        var order = OrderId.New();
        var repository = new SeedablePaymentRepository();

        var pendingCharge = Payment.Create(Tenant, order, Client, $"order-{Guid.NewGuid():N}", 5000, "Class",
            provider: PaymentProvider.LiqPay);
        repository.Seed(pendingCharge);
        repository.Seed(Payment.CreateRefundAttempt(Tenant, order, RefundOwedCharge(order), 10000,
            $"refund-{Guid.NewGuid():N}", "host_settled", Now));

        var result = await new GetTenantPaymentsInWindowQueryHandler(repository).HandleAsync(
            new GetTenantPaymentsInWindowQuery(Tenant, Now.AddDays(-1), Now.AddDays(1)), CancellationToken.None);

        Assert.Equal([pendingCharge.Id.Value], result.Select(p => p.Id).ToArray());
    }
}
