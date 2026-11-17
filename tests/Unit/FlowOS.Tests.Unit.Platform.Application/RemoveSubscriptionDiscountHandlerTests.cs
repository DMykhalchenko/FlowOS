// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #4575 — admin-only removal of a subscription discount, the counterpart to the grant.
public sealed class RemoveSubscriptionDiscountHandlerTests
{
    private static readonly SubscriptionSubject Subject = SubscriptionSubject.Studio(new TenantId(Guid.NewGuid()));
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RemovesTheDiscount_AndPersists()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        sub.GrantDiscount(100, "related party", null, Now);
        var subs = new FakeSubscriptionRepository(sub);
        var handler = new RemoveSubscriptionDiscountHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(new RemoveSubscriptionDiscountCommand(Subject, TestOperator.Context, "comp ended by agreement"), CancellationToken.None);

        Assert.Null(sub.Discount);
        Assert.Equal(1, subs.SaveCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task RemovingWithoutAReason_IsRefused_AndTheDiscountStays(string reason)
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        sub.GrantDiscount(100, "related party", null, Now);
        var subs = new FakeSubscriptionRepository(sub);
        var audit = new RecordingOperatorAuditRepository();
        var handler = new RemoveSubscriptionDiscountHandler(subs, new OperatorAuditTrail(audit));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RemoveSubscriptionDiscountCommand(Subject, TestOperator.Context, reason), CancellationToken.None));

        Assert.Equal("platform.subscription.reason_required", refusal.Message);
        Assert.NotNull(sub.Discount);
        Assert.Equal(0, subs.SaveCount);
        Assert.Empty(audit.Entries);
    }

    /// <summary>
    /// The refusal that makes the surface's key honest: a row with no discount must not offer one, and
    /// if it somehow does, nothing is written.
    /// </summary>
    [Fact]
    public async Task ASubscriptionWithNoDiscount_Refuses_AndPersistsNothing()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        var subs = new FakeSubscriptionRepository(sub);
        var handler = new RemoveSubscriptionDiscountHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RemoveSubscriptionDiscountCommand(Subject, TestOperator.Context, "comp ended by agreement"), CancellationToken.None));

        Assert.Equal("platform.subscription.no_discount_to_remove", ex.Message);
        Assert.Equal(0, subs.SaveCount);
    }

    [Fact]
    public async Task ASubjectWithNoSubscription_Throws()
    {
        var subs = new FakeSubscriptionRepository();
        var handler = new RemoveSubscriptionDiscountHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new RemoveSubscriptionDiscountCommand(Subject, TestOperator.Context, "comp ended by agreement"), CancellationToken.None));

        Assert.Equal("platform.subscription.not_found", ex.Message);
    }

    /// <summary>
    /// A CANCELLED subscription still accepts the removal — <c>RemoveDiscount</c> guards on the discount's
    /// presence, not on status, unlike <c>GrantDiscount</c>. The two keys therefore do not share a
    /// predicate, and a lingering comp on a subject that has left is exactly the row an operator needs to
    /// be able to clear.
    /// </summary>
    [Fact]
    public async Task ACancelledSubscription_StillLetsTheDiscountBeLifted()
    {
        var sub = Subscription.StartTrial(Subject, SubscriptionPlan.Pro, BillingPeriod.Month, Now, TimeSpan.FromDays(14));
        sub.GrantDiscount(100, "partner agreement", null, Now);
        sub.Cancel(Now);
        var subs = new FakeSubscriptionRepository(sub);
        var handler = new RemoveSubscriptionDiscountHandler(subs, new OperatorAuditTrail(new RecordingOperatorAuditRepository()));

        await handler.HandleAsync(new RemoveSubscriptionDiscountCommand(Subject, TestOperator.Context, "comp ended by agreement"), CancellationToken.None);

        Assert.Null(sub.Discount);
    }
}
