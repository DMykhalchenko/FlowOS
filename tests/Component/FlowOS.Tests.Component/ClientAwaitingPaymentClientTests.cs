// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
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
        var client = Person();
        var booking = Booking(client.Id, 25_000);

        var owed = await Reader([booking]).GetAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(1, 25_000), owed[client.Id]);
    }

    [Fact]
    public async Task TwoUnpaidBookingsOfOnePerson_AreSummed_AndEachPersonKeepsTheirOwn()
    {
        var anna = Person();
        var lesia = Person();

        var owed = await Reader([Booking(anna.Id, 25_000), Booking(anna.Id, 10_000), Booking(lesia.Id, 7_000)]).GetAsync(Tenant, [anna, lesia], CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(2, 35_000), owed[anna.Id]);
        Assert.Equal(new ClientAwaitingPayment(1, 7_000), owed[lesia.Id]);
    }

    // A deposit that covers part of a class leaves the rest owed — the item stays open until the order is SETTLED.
    [Fact]
    public async Task ADeposit_LeavesOnlyTheRest()
    {
        var client = Person();
        var booking = Booking(client.Id, 25_000, settledKopecks: 10_000);

        var owed = await Reader([booking]).GetAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(1, 15_000), owed[client.Id]);
    }

    // An item about to close (its payment just landed) is a debt of nothing: it counts for no one, and no «0 ₴» is drawn.
    [Fact]
    public async Task ASettledOrder_OwesNothing_AndIsAbsent()
    {
        var client = Person();

        var owed = await Reader([Booking(client.Id, 25_000, settledKopecks: 25_000)]).GetAsync(Tenant, [client], CancellationToken.None);

        Assert.Empty(owed);
    }

    // A student who booked THEMSELVES is billed as a platform actor, not as the CRM client (#4638 — measured on the local demo studio: every order there is).
    // The sum is found on the person by the account they are linked to.
    [Fact]
    public async Task APersonBilledAsTheirPlatformActor_IsFoundByTheirLinkedAccount()
    {
        var actor = PlatformActorId.New();
        var client = Person(linkedActor: actor);

        var owed = await Reader([Booking(actor, 30_000)]).GetAsync(Tenant, [client], CancellationToken.None);

        Assert.Equal(new ClientAwaitingPayment(1, 30_000), owed[client.Id]);
    }

    // Only a booking's «оплата очікується» counts, and an order whose payer is no client of the list has no row to hang the sum on.
    [Fact]
    public async Task AnItemOfAnotherKind_OrAPayerWhoIsNoClientOfTheList_IsNotAnyonesDebt()
    {
        var other = Item(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, Guid.NewGuid());
        var stranger = Booking(PlatformActorId.New(), 25_000);
        var unknownCrm = Booking(Guid.NewGuid(), 9_000);

        var owed = await Reader([stranger, unknownCrm], extraItems: [other]).GetAsync(Tenant, [Person()], CancellationToken.None);

        Assert.Empty(owed);
    }

    private static ClientDto Person(PlatformActorId? linkedActor = null) => new(
        Guid.NewGuid(), "Анна", "Шевчук", "a@example.com", null, "Active", GdprConsentGiven: true, IsErased: false,
        LinkedActorId: linkedActor?.Value, RelationshipStartedAt: Now.AddDays(-30));

    private sealed record BookingFixture(ActionItem Item, Order Order, IReadOnlyList<Payment> Payments);

    private static BookingFixture Booking(PlatformActorId actor, long amountKopecks) => Booking(PaymentClientId.ForPlatformActor(actor), amountKopecks, 0);

    private static BookingFixture Booking(Guid crmClientId, long amountKopecks, long settledKopecks = 0) =>
        Booking(PaymentClientId.ForCrmClient(crmClientId), amountKopecks, settledKopecks);

    private static BookingFixture Booking(PaymentClientId billed, long amountKopecks, long settledKopecks)
    {
        var bookingId = Guid.NewGuid();
        var subjectRef = BookingPaymentOrderId.For(bookingId);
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
