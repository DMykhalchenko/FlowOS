using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #3416 / DEC-071 — the write behind «безкоштовно» when a host adds someone to a class.
//
// The assertion that matters is not that a row appears; it is that the SAME question the pay key asks —
// GetPaymentStatusByOrderIdQuery.CanOpenCheckout — answers differently afterwards. A comp that records
// beautifully and still leaves the student offered a full charge would be the original defect with more
// rows in it, and a test that only inspects the row it just wrote cannot tell the two apart.
public sealed class RecordCompHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private sealed record Fixture(SeedablePaymentRepository Payments, SeedableOrderRepository Orders)
    {
        public RecordCompHandler Handler => new(Payments, new OrderProvisioner(Orders));
        public GetPaymentStatusByOrderIdQueryHandler Status => new(Payments, Orders);
    }

    private static Fixture NewFixture() => new(new SeedablePaymentRepository(), new SeedableOrderRepository());

    private static RecordCompCommand Comp(string subjectRef, long amountKopecks = 30_000)
        => new(Tenant, ConnectionOwner.Studio(Tenant), Client, subjectRef, amountKopecks, "Хатха-йога");

    [Fact]
    public async Task Comp_SettlesTheOrder_SoTheStudentIsNotOfferedACharge()
    {
        var fixture = NewFixture();

        await fixture.Handler.HandleAsync(Comp("booking-a"), CancellationToken.None);

        var status = await fixture.Status.HandleAsync(
            new GetPaymentStatusByOrderIdQuery(Tenant, "booking-a"), CancellationToken.None);

        Assert.Equal(0, status.OutstandingKopecks);
        Assert.False(status.CanOpenCheckout);
    }

    // The control for the assertion above (a refusal proves nothing until a should-succeed case passes the
    // same path): an order with nothing settled against it must still offer the key, or the test above
    // would pass just as well against a query that always says no.
    [Fact]
    public async Task NoComp_LeavesTheKeyOffered()
    {
        var fixture = NewFixture();
        await new OrderProvisioner(fixture.Orders)
            .EnsureAsync(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-a", 30_000, "Хатха-йога", CancellationToken.None);

        var status = await fixture.Status.HandleAsync(
            new GetPaymentStatusByOrderIdQuery(Tenant, "booking-a"), CancellationToken.None);

        Assert.Equal(30_000, status.OutstandingKopecks);
        Assert.True(status.CanOpenCheckout);
    }

    [Fact]
    public async Task Comp_WritesAnAcceptedCompRow_NotACharge()
    {
        var fixture = NewFixture();

        await fixture.Handler.HandleAsync(Comp("booking-a"), CancellationToken.None);

        var order = await fixture.Orders.FindBySubjectRefAsync(Tenant, "booking-a", CancellationToken.None);
        var rows = await fixture.Payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None);
        var row = Assert.Single(rows);

        Assert.Equal(SettlementKind.Comp, row.Kind);
        Assert.Equal(PaymentStatus.Accepted, row.Status);
        Assert.Equal("comp", row.AcceptedMethod);
    }

    // A free class is an order that owes nothing, and waiving it is still a statement someone made. The
    // zero-amount row is the whole reason Payment.Create stopped rejecting zero for non-charge kinds:
    // without it, "free" and "nobody has settled this yet" stay the same absence.
    [Fact]
    public async Task Comp_OnAFreeClass_RecordsAZeroRowRatherThanRefusing()
    {
        var fixture = NewFixture();

        await fixture.Handler.HandleAsync(Comp("booking-a", amountKopecks: 0), CancellationToken.None);

        var order = await fixture.Orders.FindBySubjectRefAsync(Tenant, "booking-a", CancellationToken.None);
        var row = Assert.Single(await fixture.Payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None));
        Assert.Equal(0, row.AmountKopecks);
    }

    // The order is the authority on its own balance. A comp entered against an order created earlier at a
    // different price must clear THAT amount, not the caller's idea of the price — otherwise a remainder
    // nobody intended survives the waiver and the student is charged for it.
    [Fact]
    public async Task Comp_AgainstAnExistingOrder_ClearsTheOrdersOwnAmount()
    {
        var fixture = NewFixture();
        await new OrderProvisioner(fixture.Orders)
            .EnsureAsync(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-a", 45_000, "Хатха-йога", CancellationToken.None);

        await fixture.Handler.HandleAsync(Comp("booking-a", amountKopecks: 30_000), CancellationToken.None);

        var status = await fixture.Status.HandleAsync(
            new GetPaymentStatusByOrderIdQuery(Tenant, "booking-a"), CancellationToken.None);
        Assert.Equal(0, status.OutstandingKopecks);
    }

    [Fact]
    public async Task Comp_Twice_UnderTheSameReference_IsRefused()
    {
        var fixture = NewFixture();
        await fixture.Handler.HandleAsync(Comp("booking-a"), CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => fixture.Handler.HandleAsync(Comp("booking-a"), CancellationToken.None));

        Assert.Equal("payment.order_already_recorded", error.Message);
    }
}
