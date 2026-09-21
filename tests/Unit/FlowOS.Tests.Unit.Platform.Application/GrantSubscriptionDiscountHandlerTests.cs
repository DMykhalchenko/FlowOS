// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4537 — admin-only grant of a subscription discount (100% = comp).
public sealed class GrantSubscriptionDiscountHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task GrantsTheDiscount_AndPersists()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var subs = new FakeSubscriptionRepository(sub);
        var handler = new GrantSubscriptionDiscountHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(new GrantSubscriptionDiscountCommand(Subject, 100, "related party", null, TestOperator.Context), CancellationToken.None);

        Assert.NotNull(sub.Discount);
        Assert.True(sub.Discount!.Value.IsFullComp);
        Assert.Equal(1, subs.SaveCount);
    }

    [Fact]
    public async Task ASubjectWithNoSubscription_Throws()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = new GrantSubscriptionDiscountHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new GrantSubscriptionDiscountCommand(Subject, 50, "promo", 3, TestOperator.Context), CancellationToken.None));
        Assert.Equal("platform.subscription.not_found", ex.Message);
    }
}
