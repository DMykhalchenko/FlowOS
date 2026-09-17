using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5797 — the retroactive half of #5739: an order provisioned before that fix shipped has no
// ClientDisplayName and nothing else re-derives it. This is the Web-layer-invoked, per-order half of
// the fix; Order's own guard (never overwriting an existing name) is covered in FlowOS.Tests.Unit.Payments.Domain.
public sealed class BackfillOrderClientDisplayNameHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private static Order SeedOrder(SeedableOrderRepository orders, string? clientDisplayName = null)
    {
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-1", 10_000, "class",
            DateTimeOffset.UtcNow, clientDisplayName);
        orders.Seed(order);
        return order;
    }

    [Fact]
    public async Task Handle_FillsANullClientDisplayName()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders);

        await new BackfillOrderClientDisplayNameHandler(orders).HandleAsync(
            new BackfillOrderClientDisplayNameCommand(Tenant, order.Id, "Оксана Ткаченко"), CancellationToken.None);

        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }

    [Fact]
    public async Task Handle_NeverOverwritesAnExistingClientDisplayName()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, clientDisplayName: "Оксана Ткаченко");

        await new BackfillOrderClientDisplayNameHandler(orders).HandleAsync(
            new BackfillOrderClientDisplayNameCommand(Tenant, order.Id, "Хтось Інший"), CancellationToken.None);

        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }

    [Fact]
    public async Task Handle_IsANoOp_WhenTheOrderDoesNotExist()
    {
        var orders = new SeedableOrderRepository();

        var exception = await Record.ExceptionAsync(() => new BackfillOrderClientDisplayNameHandler(orders).HandleAsync(
            new BackfillOrderClientDisplayNameCommand(Tenant, new OrderId(Guid.NewGuid()), "Оксана Ткаченко"), CancellationToken.None));

        Assert.Null(exception);
    }
}
