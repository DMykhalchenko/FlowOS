using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #7329 (A7) — the host's «Нагадати» through the application layer: the order is found by its subject in the host's own tenant, and
// another studio's host cannot reach it.
public sealed class RemindToPayHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private readonly TenantId _tenant = TenantId.New();
    private readonly PlatformActorId _host = PlatformActorId.New();
    private readonly SeedableOrderRepository _orders = new();
    private readonly SeedablePaymentRepository _payments = new();
    private readonly FixedClock _clock = new(Now);

    private RemindToPayHandler Handler() => new(_orders, _payments, _clock);

    private Order Seed(TenantId tenant, string subject = "booking-1", long amount = 30000, ConnectionOwner? payee = null)
    {
        var order = Order.Create(tenant, payee ?? ConnectionOwner.Studio(tenant), Client, subject, amount, "class", Now.AddDays(-1));
        order.ClearDomainEvents();
        _orders.Seed(order);
        return order;
    }

    [Fact]
    public async Task TheHostOfTheStudio_RemindsAnUnpaidOrder()
    {
        var order = Seed(_tenant);

        await Handler().HandleAsync(new RemindToPayCommand(_tenant, ConnectionOwner.Studio(_tenant), "booking-1", _host), default);

        Assert.Equal(_host, Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>()).RequestedBy);
        Assert.Equal(Now, order.LastReminderRequestedAt);
    }

    [Fact]
    public async Task AnUnknownSubject_IsNotFound()
    {
        Seed(_tenant);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new RemindToPayCommand(_tenant, ConnectionOwner.Studio(_tenant), "booking-404", _host), default));

        Assert.Equal("payment.order_not_found", ex.Message);
    }

    // The tenant is the host's own; another studio's host naming the same subject reaches nothing, and learns nothing but «not found».
    [Fact]
    public async Task AnotherStudiosHost_CannotReachTheOrder()
    {
        var order = Seed(_tenant);
        var otherStudio = TenantId.New();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new RemindToPayCommand(otherStudio, ConnectionOwner.Studio(otherStudio), "booking-1", PlatformActorId.New()), default));

        Assert.Equal("payment.order_not_found", ex.Message);
        Assert.Empty(order.DomainEvents);
        Assert.Null(order.LastReminderRequestedAt);
    }

    [Fact]
    public async Task ASecondRequestInTheSameDay_IsRefused()
    {
        Seed(_tenant);
        await Handler().HandleAsync(new RemindToPayCommand(_tenant, ConnectionOwner.Studio(_tenant), "booking-1", _host), default);
        _clock.Now = Now.AddHours(3);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new RemindToPayCommand(_tenant, ConnectionOwner.Studio(_tenant), "booking-1", PlatformActorId.New()), default));

        Assert.Equal("payment.reminder_too_soon", ex.Message);
    }

    // #11704 (INV-PAY-040) — an order owed to a practitioner is theirs alone to chase: the studio whose hall it is may not ask for the money.
    [Fact]
    public async Task ThePractitionerPayee_RemindsTheirOrder_AndTheStudioOfTheHallIsRefused()
    {
        var teacher = PlatformActorId.New();
        var order = Seed(_tenant, payee: ConnectionOwner.Practitioner(teacher));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler().HandleAsync(new RemindToPayCommand(_tenant, ConnectionOwner.Studio(_tenant), "booking-1", _host), default));

        Assert.Equal("payment.actor_not_payee", refused.Message);
        Assert.Empty(order.DomainEvents);
        Assert.Null(order.LastReminderRequestedAt);

        await Handler().HandleAsync(new RemindToPayCommand(_tenant, ConnectionOwner.Practitioner(teacher), "booking-1", teacher), default);

        Assert.Equal(teacher, Assert.Single(order.DomainEvents.OfType<PaymentReminderRequested>()).RequestedBy);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
