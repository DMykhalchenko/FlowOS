using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #8657 (AUD-MEMB-006) — what MembershipGrantOnSettlementHandler ALONE does when a settlement arrives for a
// purchase that is already Cancelled while its order was NOT voided: no membership, the payment untouched,
// and a warning that says who records the refund. Layer 1 pinned this as «no refund anywhere»; the owner
// ruled on 2026-10-27 that the obligation is Payments' RefundOwed, and layer 2 writes it in a SIBLING handler
// (PaymentRefundOwedOnSettlementOfCancelledMembershipPurchaseHandlerTests) so this handler stays free of
// Payments' repositories — the payment staying Completed below is that division, not a gap.
//
// The order-voided half is #3821's (PaymentRefundOwedOnSettlementOfVoidedOrderHandler) and is not the
// subject here — the order below is left standing on purpose.
public sealed class MembershipGrantOnSettlementOfCancelledPurchaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task SettlementAfterCancel_WithOrderNotVoided_GrantsNothing_AndLeavesTheRefundToThePaymentsHandlers()
    {
        var purchase = CancelledPurchase();
        var providerRef = MembershipPurchaseOrderId.For(purchase.Id.Value);
        var order = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId), providerRef,
            180000, purchase.PlanName, Now);

        // The late LiqPay callback: the row aged out (Expired) and the provider then reports success.
        var payment = Payment.Create(_tenant, order.Id, PaymentClientId.ForCrmClient(_clientId), providerRef, 180000, purchase.PlanName);
        payment.Expire(Now);
        payment.MarkCompleted("{\"status\":\"success\"}", Now.AddMinutes(20));

        var memberships = Substitute.For<IMembershipRepository>();
        var purchases = Substitute.For<IMembershipPurchaseRepository>();
        purchases.FindAsync(purchase.Id, _tenant, Arg.Any<CancellationToken>()).Returns(purchase);
        var logger = new CapturingLogger<MembershipOnPaymentCompletedHandler>();
        var handler = new MembershipOnPaymentCompletedHandler(
            purchases, memberships, Substitute.For<IMembershipGiftRepository>(), new StudioTime(new ConfigurationBuilder().Build()), logger);

        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
            JsonSerializer.Serialize(new PaymentCompleted(_tenant, payment.Id, providerRef, Now.AddMinutes(20))),
            Now.AddMinutes(20));

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(MembershipPurchaseStatus.Cancelled, purchase.Status);
        Assert.Null(purchase.MembershipId);
        await memberships.DidNotReceive().AddAsync(Arg.Any<Membership>(), Arg.Any<CancellationToken>());
        await purchases.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());

        Assert.False(order.IsVoided);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Null(payment.RefundOwedAt);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains("the payments handlers record the refund obligation", entry.Message);
        Assert.Contains("membership_purchase.payment_expired", entry.Message);
    }

    private MembershipPurchase CancelledPurchase()
    {
        var plan = MembershipPlan.Create(_tenant, "Безліміт на місяць", 0, true, 30, priceKopecks: 180000, scope: PlanScope.Group);
        var purchase = MembershipPurchase.Request(plan, new MembershipClientId(_clientId), Now);
        purchase.Cancel("membership_purchase.payment_expired", Now.AddMinutes(15));
        return purchase;
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
