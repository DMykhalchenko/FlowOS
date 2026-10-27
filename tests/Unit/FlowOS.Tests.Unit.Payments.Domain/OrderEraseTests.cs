using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #8697 — the Payments ruling in data-retention.md: an erased order keeps the ledger and loses the client.
public sealed class OrderEraseTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 12, 0, 0, TimeSpan.Zero);

    private static Order NewOrder(Guid? crmClient = null, long amount = 30000)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(crmClient ?? Guid.NewGuid()),
            "booking-1", amount, "Хатха-йога з Оленою", Now.AddDays(-1));
        order.BackfillClientDisplayName("Марія Іваненко");
        order.ClearDomainEvents();
        return order;
    }

    [Fact]
    public void Erase_ReplacesTheClient_AndScrubsTheNameAndTheFreeText()
    {
        var clientId = Guid.NewGuid();
        var order = NewOrder(clientId);

        order.Erase(Now);

        Assert.NotEqual(clientId, order.ClientId.Value);
        Assert.Null(order.ClientDisplayName);
        Assert.Equal(string.Empty, order.Description);
    }

    [Fact]
    public void Erase_KeepsWhatTheLedgerNeeds()
    {
        var order = NewOrder(amount: 45000);
        var payee = order.Payee;
        var createdAt = order.CreatedAt;
        var payBy = order.PayByUtc;

        order.Erase(Now);

        Assert.Equal(45000, order.AmountDueKopecks);
        Assert.Equal(payee, order.Payee);
        Assert.Equal(createdAt, order.CreatedAt);
        Assert.Equal(payBy, order.PayByUtc);
        Assert.Equal(["booking-1"], order.SubjectRefs);
        Assert.Equal(Tenant, order.TenantId);
    }

    [Fact]
    public void Erase_LeavesTheOutstandingBalanceUnchanged()
    {
        var order = NewOrder(amount: 30000);
        SettlementLine[] settlements = [new(SettlementKind.Charge, 12000, PaymentStatus.Completed)];
        var before = order.OutstandingKopecks(settlements);

        order.Erase(Now);

        Assert.Equal(18000, before);
        Assert.Equal(before, order.OutstandingKopecks(settlements));
    }

    [Fact]
    public void Erase_RaisesOneEvent_ThatNamesNoClient()
    {
        var order = NewOrder();

        order.Erase(Now);

        var raised = Assert.Single(order.DomainEvents.OfType<OrderClientErased>());
        Assert.Equal(Tenant, raised.TenantId);
        Assert.Equal(order.Id, raised.OrderId);
        Assert.Equal(Now, raised.OccurredAt);
        Assert.DoesNotContain(typeof(OrderClientErased).GetProperties(), p => p.PropertyType == typeof(PaymentClientId));
    }

    [Fact]
    public void Erase_IsIdempotent_OnRepeat()
    {
        var order = NewOrder();
        order.Erase(Now);
        var erasedAs = order.ClientId;
        order.ClearDomainEvents();

        order.Erase(Now.AddDays(1));

        Assert.Equal(erasedAs, order.ClientId);
        Assert.Empty(order.DomainEvents);
    }

    [Fact]
    public void Erase_GivesTwoErasedOrdersOfOneTenantDifferentPlaceholders()
    {
        var one = NewOrder();
        var two = NewOrder();

        one.Erase(Now);
        two.Erase(Now);

        Assert.NotEqual(one.ClientId, two.ClientId);
    }

    [Fact]
    public void Erase_KeepsTheKindOfTheClientIdentitySpace()
    {
        var order = NewOrder();

        order.Erase(Now);

        Assert.Equal(PaymentClientKind.CrmClient, order.ClientId.Kind);
    }
}
