using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #3443 / ADR-0017 — the write behind a reschedule. The one thing worth asserting here is what it does
// NOT do: it settles nothing, refunds nothing and creates nothing. A reschedule moves which booking the
// order stands for; the money already recorded against it is untouched, which is precisely why the new
// booking reads as paid without a second row being minted for it.
public sealed class RepointOrderSubjectHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    private static Order SeedOrder(SeedableOrderRepository orders, string subjectRef, long amountDueKopecks = 10_000)
    {
        var order = Order.Create(Tenant, new PaymentClientId(Guid.NewGuid()), subjectRef, amountDueKopecks, "class", DateTimeOffset.UtcNow);
        orders.Seed(order);
        return order;
    }

    [Fact]
    public async Task Repoint_MovesTheOrderToTheNewSubject_AndKeepsTheOldOneInTheTrail()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a");

        await new RepointOrderSubjectHandler(orders)
            .HandleAsync(new RepointOrderSubjectCommand(Tenant, "booking-a", "booking-b"), CancellationToken.None);

        Assert.Equal(["booking-a", "booking-b"], order.SubjectRefs);
        Assert.Equal("booking-b", order.CurrentSubjectRef);
    }

    [Fact]
    public async Task Repoint_LeavesTheAmountDueUntouched()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a", amountDueKopecks: 25_000);

        await new RepointOrderSubjectHandler(orders)
            .HandleAsync(new RepointOrderSubjectCommand(Tenant, "booking-a", "booking-b"), CancellationToken.None);

        // Nothing settles a debt by moving it: an order that owed its full price before the reschedule
        // owes exactly that after it.
        Assert.Equal(25_000, order.AmountDueKopecks);
    }

    [Fact]
    public async Task Repoint_NoOrderForThatSubject_CreatesNothing()
    {
        // The ordinary case for a booking that never reached checkout. An order states what is OWED, so
        // minting one here would invent a debt the studio never charged.
        var orders = new SeedableOrderRepository();

        await new RepointOrderSubjectHandler(orders)
            .HandleAsync(new RepointOrderSubjectCommand(Tenant, "booking-a", "booking-b"), CancellationToken.None);

        Assert.Null(await orders.FindBySubjectRefAsync(Tenant, "booking-b", CancellationToken.None));
    }

    [Fact]
    public async Task Repoint_AnotherTenantsOrder_IsNotReached()
    {
        var orders = new SeedableOrderRepository();
        var other = Order.Create(TenantId.New(), new PaymentClientId(Guid.NewGuid()), "booking-a", 10_000, "class", DateTimeOffset.UtcNow);
        orders.Seed(other);

        await new RepointOrderSubjectHandler(orders)
            .HandleAsync(new RepointOrderSubjectCommand(Tenant, "booking-a", "booking-b"), CancellationToken.None);

        Assert.Equal(["booking-a"], other.SubjectRefs);
    }

    [Fact]
    public async Task Repoint_RepeatedDelivery_DoesNotGrowTheTrail()
    {
        var orders = new SeedableOrderRepository();
        var order = SeedOrder(orders, "booking-a");
        var handler = new RepointOrderSubjectHandler(orders);
        var command = new RepointOrderSubjectCommand(Tenant, "booking-a", "booking-b");

        await handler.HandleAsync(command, CancellationToken.None);
        // The second call now resolves the order by its OLD subject too — the trail is append-only — so
        // this is the real at-least-once shape, not a contrived one.
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(["booking-a", "booking-b"], order.SubjectRefs);
    }
}
