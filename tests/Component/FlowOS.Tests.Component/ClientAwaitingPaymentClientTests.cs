// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #8286 step 6b — «чекає N ₴»: what each person still owes for their bookings. The reader starts from the OPEN «оплата очікується» items the studio
// holds, finds each booking's order, and takes the domain's own outstanding sum — so a deposit leaves the rest, and a settled order is nothing.
public sealed class ClientAwaitingPaymentClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task APersonWithOneUnpaidBooking_OwesItsAmount()
    {
        var client = Guid.NewGuid();
        var booking = Booking(client, 25_000);

        var owed = await Reader([booking]).GetAsync(Tenant, CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(1, 25_000), owed[client]);
    }

    [Fact]
    public async Task TwoUnpaidBookingsOfOnePerson_AreSummed_AndEachPersonKeepsTheirOwn()
    {
        var anna = Guid.NewGuid();
        var lesia = Guid.NewGuid();

        var owed = await Reader([Booking(anna, 25_000), Booking(anna, 10_000), Booking(lesia, 7_000)]).GetAsync(Tenant, CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(2, 35_000), owed[anna]);
        Assert.Equal(new ClientAwaitingPayment(1, 7_000), owed[lesia]);
    }

    // A deposit that covers part of a class leaves the rest owed — the item stays open until the order is SETTLED.
    [Fact]
    public async Task ADeposit_LeavesOnlyTheRest()
    {
        var client = Guid.NewGuid();
        var booking = Booking(client, 25_000, settledKopecks: 10_000);

        var owed = await Reader([booking]).GetAsync(Tenant, CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(1, 15_000), owed[client]);
    }

    // An item about to close (its payment just landed) is a debt of nothing: it counts for no one, and no «0 ₴» is drawn.
    [Fact]
    public async Task ASettledOrder_OwesNothing_AndIsAbsent()
    {
        var client = Guid.NewGuid();

        var owed = await Reader([Booking(client, 25_000, settledKopecks: 25_000)]).GetAsync(Tenant, CancellationToken.None);

        Assert.Empty(owed);
    }

    // Only a booking's «оплата очікується» counts, and only an order billed to a CRM client has a row to hang it on.
    [Fact]
    public async Task AnItemOfAnotherKind_OrAnOrderOfAPlatformActor_IsNotAnyonesDebt()
    {
        var other = Item(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Guid.NewGuid());
        var actorBooking = Booking(Guid.NewGuid(), 25_000, billedToCrmClient: false);

        var owed = await Reader([actorBooking], extraItems: [other]).GetAsync(Tenant, CancellationToken.None);

        Assert.Empty(owed);
    }

    private sealed record BookingFixture(ActionItem Item, Order Order, IReadOnlyList<Payment> Payments);

    private static BookingFixture Booking(Guid crmClientId, long amountKopecks, long settledKopecks = 0, bool billedToCrmClient = true)
    {
        var bookingId = Guid.NewGuid();
        var subjectRef = BookingPaymentOrderId.For(bookingId);
        var billed = billedToCrmClient ? PaymentClientId.ForCrmClient(crmClientId) : PaymentClientId.ForPlatformActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New());
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), billed, subjectRef, amountKopecks, "class", Now);
        var payments = new List<Payment>();
        if (settledKopecks > 0)
        {
            var payment = Payment.Create(Tenant, order.Id, billed, subjectRef, settledKopecks, "class");
            payment.Accept("cash", Now);
            payments.Add(payment);
        }

        return new BookingFixture(Item(ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, bookingId), order, payments);
    }

    private static ActionItem Item(ActionItemType type, ActionItemSubjectKind kind, Guid subjectId) =>
        ActionItem.Create(Tenant, ActionItemRecipient.ForSpace(Tenant), type, kind, subjectId, Now, Now);

    private static ClientAwaitingPaymentClient Reader(IReadOnlyList<BookingFixture> bookings, IReadOnlyList<ActionItem>? extraItems = null)
    {
        var items = Substitute.For<IActionItemRepository>();
        items.GetOpenVisibleAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<ActionItem>>(
                [.. bookings.Select(b => b.Item), .. extraItems ?? []]));

        var orders = Substitute.For<IOrderRepository>();
        var payments = Substitute.For<IPaymentRepository>();
        foreach (var booking in bookings)
        {
            orders.FindBySubjectRefAsync(Tenant, BookingPaymentOrderId.For(booking.Item.SubjectId), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<Order?>(booking.Order));
            payments.GetByOrderAsync(booking.Order.Id, Tenant, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult(booking.Payments));
        }

        var services = new ServiceCollection()
            .AddSingleton(items).AddSingleton(orders).AddSingleton(payments)
            .BuildServiceProvider();
        return new ClientAwaitingPaymentClient(services.GetRequiredService<IServiceScopeFactory>(), new FixedTime(Now));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
