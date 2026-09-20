// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5942 — the number on the «Оплати» ring cell: the unsettled half the cell already places above
// «зараз». The claim under test is the PREDICATE, not the plumbing: a count that took every status
// would render the tenant's whole ledger on the badge, a digit that only grows.
//
// SeedablePaymentRepository answers CountByTenantAsync from its own store rather than with a flat zero,
// so this test can actually fail if the handler stops asking for Pending — a fake that always said 0
// would pass with the filter deleted.
public sealed class GetPendingPaymentCountQueryTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task Count_IsUnsettledRowsOfThisTenantOnly()
    {
        var payments = new SeedablePaymentRepository();

        payments.Seed(Pending("order-1"));
        payments.Seed(Pending("order-2"));

        // Settled by the operator — no longer anybody's next move, so not counted.
        var accepted = Pending("order-3");
        accepted.Accept("cash", DateTimeOffset.UtcNow);
        payments.Seed(accepted);

        // Money owed BACK, with no provider call made: DEC-069's own words are that a human settles it
        // manually, so it is an outstanding move and IS counted. Counting only Pending would leave a
        // studio owing three refunds looking at a bare cell (#5942 review).
        var owed = Pending("order-6");
        owed.MarkCompleted("{}", DateTimeOffset.UtcNow);
        owed.MarkRefundOwed(RefundOwedReason.BookingCancelled, DateTimeOffset.UtcNow);
        payments.Seed(owed);

        // Settled by the provider — the history half of the cell, below «зараз».
        var completed = Pending("order-4");
        completed.MarkCompleted("{}", DateTimeOffset.UtcNow);
        payments.Seed(completed);

        // Another studio's pending row — the control that separates "this tenant's" from "any".
        payments.Seed(Payment.Create(
            TenantId.New(), OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), "order-5", 50_000, "Хатха-йога"));

        var handler = new GetPendingPaymentCountQueryHandler(payments);

        Assert.Equal(3, await handler.HandleAsync(new GetPendingPaymentCountQuery(Tenant), CancellationToken.None));
        Assert.Equal(0, await handler.HandleAsync(new GetPendingPaymentCountQuery(TenantId.New()), CancellationToken.None));
    }

    private static Payment Pending(string providerOrderRef)
        => Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), providerOrderRef, 50_000, "Хатха-йога");
}
