using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #8697 — the Payments ruling in data-retention.md: an erased settlement keeps the ledger and loses the client,
// the free text that can name them, the raw provider payload and the host-typed refund reason.
public sealed class PaymentEraseTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private static Payment Refunded(Guid? crmClient = null)
    {
        var payment = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(crmClient ?? Guid.NewGuid()),
            $"order-{Guid.NewGuid():N}", 25000, "Хатха-йога з Оленою", clientDisplayName: "Марія Іваненко");
        payment.MarkCompleted("{\"maskedPan\":\"4149****1234\",\"payer\":\"Марія\"}", Now.AddHours(-3));
        payment.MarkRefunded("Марія не змогла прийти, хворіє", Now.AddHours(-1));
        payment.ClearDomainEvents();
        return payment;
    }

    [Fact]
    public void Erase_ReplacesTheClient_AndClearsEveryPersonalField()
    {
        var clientId = Guid.NewGuid();
        var payment = Refunded(clientId);

        payment.Erase(Now);

        Assert.NotEqual(clientId, payment.ClientId.Value);
        Assert.Null(payment.ClientDisplayName);
        Assert.Equal(string.Empty, payment.Description);
        Assert.Null(payment.CallbackData);
        Assert.Null(payment.RefundReason);
    }

    [Fact]
    public void IsClientErased_IsFalseUntilTheRowIsErased_ThenTrue()
    {
        var payment = Refunded();
        Assert.False(payment.IsClientErased);

        payment.Erase(Now);

        Assert.True(payment.IsClientErased);
    }

    [Fact]
    public void Erase_KeepsTheLedgerRowAsItWas()
    {
        var payment = Refunded();
        var (amount, status, kind, orderRef, createdAt, completedAt, refundedAt) =
            (payment.AmountKopecks, payment.Status, payment.Kind, payment.ProviderOrderRef, payment.CreatedAt, payment.CompletedAt, payment.RefundedAt);

        payment.Erase(Now);

        Assert.Equal(amount, payment.AmountKopecks);
        Assert.Equal(status, payment.Status);
        Assert.Equal(kind, payment.Kind);
        Assert.Equal(orderRef, payment.ProviderOrderRef);
        Assert.Equal(createdAt, payment.CreatedAt);
        Assert.Equal(completedAt, payment.CompletedAt);
        Assert.Equal(refundedAt, payment.RefundedAt);
        Assert.Equal(Tenant, payment.TenantId);
    }

    [Fact]
    public void Erase_LeavesTheOrdersBalanceUnchanged()
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            "booking-1", 25000, "Хатха-йога", Now.AddDays(-1));
        var payment = Payment.Create(Tenant, order.Id, order.ClientId, "ref-1", 25000, "Хатха-йога");
        payment.MarkCompleted("{}", Now.AddHours(-3));
        SettlementLine Line() => new(payment.Kind, payment.AmountKopecks, payment.Status);
        var before = order.OutstandingKopecks([Line()]);

        payment.Erase(Now);

        Assert.Equal(0, before);
        Assert.Equal(before, order.OutstandingKopecks([Line()]));
    }

    [Fact]
    public void Erase_RaisesOneEvent_ThatNamesNoClient()
    {
        var payment = Refunded();

        payment.Erase(Now);

        var raised = Assert.Single(payment.DomainEvents.OfType<PaymentClientErased>());
        Assert.Equal(Tenant, raised.TenantId);
        Assert.Equal(payment.Id, raised.PaymentId);
        Assert.Equal(Now, raised.OccurredAt);
        Assert.DoesNotContain(typeof(PaymentClientErased).GetProperties(), p => p.PropertyType == typeof(PaymentClientId));
    }

    [Fact]
    public void Erase_IsIdempotent_OnRepeat()
    {
        var payment = Refunded();
        payment.Erase(Now);
        var erasedAs = payment.ClientId;
        payment.ClearDomainEvents();

        payment.Erase(Now.AddDays(1));

        Assert.Equal(erasedAs, payment.ClientId);
        Assert.Empty(payment.DomainEvents);
    }

    [Fact]
    public void Erase_OfAPendingRowWithNothingToScrub_StillReplacesTheClient()
    {
        var clientId = Guid.NewGuid();
        var payment = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(clientId), "ref-2", 1000, "x");
        payment.ClearDomainEvents();

        payment.Erase(Now);

        Assert.NotEqual(clientId, payment.ClientId.Value);
        Assert.Single(payment.DomainEvents.OfType<PaymentClientErased>());
    }

    [Fact]
    public void Erase_GivesTwoErasedPaymentsOfOneTenantDifferentPlaceholders()
    {
        var one = Refunded();
        var two = Refunded();

        one.Erase(Now);
        two.Erase(Now);

        Assert.NotEqual(one.ClientId, two.ClientId);
    }
}
