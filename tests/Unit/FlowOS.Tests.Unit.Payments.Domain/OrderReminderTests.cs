using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #7329 (A7) — the host's manual «Нагадати». One reminder per order per ReminderInterval, only while something is still owed; it records
// that it was asked and announces it, and moves no money.
public sealed class OrderReminderTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Host = PlatformActorId.New();

    private static Order NewOrder(long amount = 30000, string subject = "booking-1")
        => Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, subject, amount, "Хатха-йога", Now.AddDays(-1));

    private static SettlementLine Line(PaymentStatus status, long kopecks = 30000, SettlementKind kind = SettlementKind.Charge)
        => new(kind, kopecks, status);

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void AnUnpaidOrder_RaisesOneReminder_NamingWhatIsOwedAndWhoAsked()
    {
        var order = NewOrder(amount: 30000, subject: "booking-7");
        order.ClearDomainEvents();

        order.RequestReminder([], Host, Now);

        var raised = Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>());
        Assert.Equal(Tenant, raised.TenantId);
        Assert.Equal(order.Id, raised.OrderId);
        Assert.Equal(Client, raised.ClientId);
        Assert.Equal("booking-7", raised.SubjectRef);
        Assert.Equal(30000, raised.OutstandingKopecks);
        Assert.Equal(Host, raised.RequestedBy);
        Assert.Equal(Now, raised.OccurredAt);
        Assert.Equal(Now, order.LastReminderRequestedAt);
    }

    [Fact]
    public void APartlyPaidOrder_RemindsOfTheRest()
    {
        var order = NewOrder(amount: 30000);
        order.ClearDomainEvents();

        order.RequestReminder([Line(PaymentStatus.Completed, 10000)], Host, Now);

        Assert.Equal(20000, Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>()).OutstandingKopecks);
    }

    [Fact]
    public void APaidOrder_HasNothingToRemindAbout()
    {
        var order = NewOrder();

        Assert.Equal("payment.order_already_settled", KeyOf(() => order.RequestReminder([Line(PaymentStatus.Completed)], Host, Now)));
        Assert.Equal("payment.order_already_settled", KeyOf(() => order.RequestReminder([Line(PaymentStatus.Accepted)], Host, Now)));
    }

    [Fact]
    public void AFreeOrder_HasNothingToRemindAbout() =>
        Assert.Equal("payment.order_already_settled", KeyOf(() => NewOrder(amount: 0).RequestReminder([], Host, Now)));

    [Fact]
    public void AVoidedOrder_IsRefused_BeforeAnythingElse()
    {
        var order = NewOrder();
        order.Void([], "booking_cancelled", Now.AddHours(-1));

        Assert.Equal("payment.order_voided", KeyOf(() => order.RequestReminder([], Host, Now)));
    }

    [Fact]
    public void AnOrderWhoseWindowLapsed_IsRefused()
    {
        var order = NewOrder();
        order.LapseWithoutAttempt(Now.AddHours(-1));

        Assert.Equal("payment.order_lapsed", KeyOf(() => order.RequestReminder([], Host, Now)));
    }

    [Theory]
    [InlineData(PaymentStatus.Refunded)]
    [InlineData(PaymentStatus.RefundOwed)]
    public void AnOrderWithMoneyBack_IsRefused(PaymentStatus status) =>
        Assert.Equal("payment.order_refunded", KeyOf(() => NewOrder(amount: 60000).RequestReminder([Line(status)], Host, Now)));

    [Fact]
    public void AnOrderWithARefundRow_IsRefused() =>
        Assert.Equal("payment.order_refunded", KeyOf(() =>
            NewOrder(amount: 60000).RequestReminder([Line(PaymentStatus.Completed, 20000, SettlementKind.Refund)], Host, Now)));

    [Fact]
    public void WhenEveryAttemptExpired_TheLinkIsDead_AndAReminderIsRefused() =>
        Assert.Equal("payment.order_attempt_expired", KeyOf(() => NewOrder().RequestReminder([Line(PaymentStatus.Expired)], Host, Now)));

    [Fact]
    public void AnExpiredAttemptBesideALiveOne_DoesNotBlockAReminder()
    {
        var order = NewOrder();
        order.ClearDomainEvents();

        order.RequestReminder([Line(PaymentStatus.Expired), Line(PaymentStatus.Pending)], Host, Now);

        Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>());
    }

    [Fact]
    public void ASecondReminderWithinTheInterval_IsRefused_AndLeavesNoTrace()
    {
        var order = NewOrder();
        order.RequestReminder([], Host, Now);
        order.ClearDomainEvents();

        var key = KeyOf(() => order.RequestReminder([], Host, Now + Order.ReminderInterval - TimeSpan.FromSeconds(1)));

        Assert.Equal("payment.reminder_too_soon", key);
        Assert.Empty(order.DomainEvents);
        Assert.Equal(Now, order.LastReminderRequestedAt);
    }

    [Fact]
    public void AReminderAtTheEndOfTheInterval_IsAllowed()
    {
        var order = NewOrder();
        order.RequestReminder([], Host, Now);
        order.ClearDomainEvents();

        order.RequestReminder([], Host, Now + Order.ReminderInterval);

        Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>());
        Assert.Equal(Now + Order.ReminderInterval, order.LastReminderRequestedAt);
    }

    [Fact]
    public void ARefusedRequest_DoesNotUseUpTheInterval()
    {
        var order = NewOrder();
        Assert.Equal("payment.order_already_settled", KeyOf(() => order.RequestReminder([Line(PaymentStatus.Completed)], Host, Now)));
        order.ClearDomainEvents();

        order.RequestReminder([], Host, Now.AddMinutes(1));

        Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>());
    }

    [Fact]
    public void WithoutARequester_NothingIsAnnounced()
    {
        var order = NewOrder();
        order.ClearDomainEvents();

        Assert.Equal("payment.reminder_requester_required", KeyOf(() => order.RequestReminder([], new PlatformActorId(Guid.Empty), Now)));
        Assert.Empty(order.DomainEvents);
        Assert.Null(order.LastReminderRequestedAt);
    }

    // #9386 — the host's list asks this before it offers «Нагадати»; RequestReminder refuses with the same answer, so a row never offers what the domain turns down.
    [Fact]
    public void ReminderRefusal_IsNullForAnUnpaidOrder_AndForOneOnlyWaitingOutTheRateLimit()
    {
        var order = NewOrder();
        Assert.Null(order.ReminderRefusal([]));

        order.RequestReminder([], Host, Now);

        Assert.Null(order.ReminderRefusal([]));
    }

    [Fact]
    public void ReminderRefusal_NamesWhyAnOrderCannotBeRemindedAbout()
    {
        var settled = NewOrder();
        var voided = NewOrder();
        voided.Void([], "host.dismissed", Now);
        var lapsed = NewOrder();
        lapsed.LapseWithoutAttempt(Now);
        var refunded = NewOrder();
        var expired = NewOrder();

        Assert.Equal("payment.order_already_settled", settled.ReminderRefusal([Line(PaymentStatus.Completed)]));
        Assert.Equal("payment.order_voided", voided.ReminderRefusal([]));
        Assert.Equal("payment.order_lapsed", lapsed.ReminderRefusal([]));
        Assert.Equal("payment.order_refunded", refunded.ReminderRefusal([Line(PaymentStatus.RefundOwed, 0)]));
        Assert.Equal("payment.order_attempt_expired", expired.ReminderRefusal([Line(PaymentStatus.Expired, 0)]));
    }
}
