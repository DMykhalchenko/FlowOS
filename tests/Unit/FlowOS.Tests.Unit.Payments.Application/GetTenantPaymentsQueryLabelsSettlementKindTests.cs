// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5098 — GetTenantPaymentsQuery/PaymentDto let a refund settlement (SettlementKind.Refund) sit among
// ordinary payments with nothing distinguishing it. MarkRefundConfirmed leaves a refund row Completed —
// the exact same Status string an ordinary completed charge carries — so Status alone cannot tell them
// apart and a consumer summing "money received" over this list would count money returned. The assertion
// is deliberately two-part, matching the issue's regression requirement: rows must be distinguishable by
// Kind, AND the paged total must still agree with the row count — a fix that labels the DTO but leaves
// the count answering a different question (or a future filter applied to one path and not the other)
// must still fail this test.
public sealed class GetTenantPaymentsQueryLabelsSettlementKindTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task ARefundSettlement_IsLabelledApartFromAnOrdinaryCompletedCharge()
    {
        var repository = new SeedablePaymentRepository();

        var charge = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 10000, "Class",
            provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", Now);
        repository.Seed(charge);

        var refundedCharge = Payment.Create(Tenant, OrderId.New(), Client, $"order-{Guid.NewGuid():N}", 5000, "Class",
            provider: PaymentProvider.LiqPay);
        refundedCharge.MarkCompleted("callback", Now);
        refundedCharge.MarkRefundOwed("booking.cancelled", Now);
        var refund = Payment.CreateRefundAttempt(Tenant, refundedCharge.OrderId, refundedCharge, 5000,
            $"refund-{Guid.NewGuid():N}", "host_settled", Now);
        refund.MarkRefundConfirmed(Now);
        repository.Seed(refund);

        var handler = new GetTenantPaymentsQueryHandler(repository);
        var result = await handler.HandleAsync(
            new GetTenantPaymentsQuery(Tenant, PageRequest.Of(1, 50)), CancellationToken.None);

        Assert.All(result.Items, p => Assert.Equal("Completed", p.Status));

        var byId = result.Items.ToDictionary(p => p.Id);
        Assert.Equal("Charge", byId[charge.Id.Value].Kind);
        Assert.Equal("Refund", byId[refund.Id.Value].Kind);

        Assert.Equal(result.Items.Count, result.TotalCount);
    }
}
