// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5084 — «Оплати»'s pending group is the host's CHARGE group, and `PaymentStatus.Pending` alone stopped
// identifying one. A refund attempt is Pending by construction: CreateRefundAttempt writes the row before
// the provider call, deliberately, so the DB constraint can close the TOCTOU window. Until this filter,
// every in-flight refund therefore appeared in the host's feed as a row awaiting acceptance — amount,
// method chooser and a «Прийняти» key — and accepting one recorded money RECEIVED on the row that exists
// to send money OUT.
public sealed class GetPendingPaymentsForHostQueryTests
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
}
