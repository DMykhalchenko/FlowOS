using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7329 (A7) - «оплата очікується»: the studio's item for a booking whose order still owes money. Opened by OrderCreated, closed by the
// payment that settles the order or by the voiding of the obligation, through the real handlers and repositories, fed the payload exactly as
// the outbox stores it (the event serialised by System.Text.Json).
public sealed class PaymentAwaitingActionItemTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    // The Payments store is a double: the in-memory EF provider cannot materialise Order's complex client reference, and what these
    // handlers need from it is only «the order for this subject» and «its settlement rows».
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly List<Payment> _rows = [];

    private readonly FixedTime _time = new(Now);
    private readonly Guid _booking = Guid.NewGuid();

    public void Dispose()
    {
        _notifications.Dispose();
    }

    private ActionItemRepository Items() => new(_notifications);

    private readonly RecordingLogger<PaymentAwaitingResolver> _log = new();

    private PaymentAwaitingResolver Resolver() =>
        new(new ResolveActionItemsHandler(Items()), _orders, _payments, _time, _log);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(
            OutboxMessage.For(Studio, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now),
            CancellationToken.None);

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    private async Task<Order> SeedOrderAsync(long amount = 30000, string? subject = null, ConnectionOwner? payee = null)
    {
        var order = Order.Create(Studio, payee ?? ConnectionOwner.Studio(Studio), Client, subject ?? BookingPaymentOrderId.For(_booking), amount, "class", Now);
        _orders.FindBySubjectRefAsync(Studio, order.CurrentSubjectRef, Arg.Any<CancellationToken>()).Returns(order);
        _orders.FindAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(order);
        _payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult<IReadOnlyList<Payment>>([.. _rows]));
        await Task.CompletedTask;
        return order;
    }

    private async Task AcceptAsync(Order order, long amount, string providerOrderRef)
    {
        var payment = Payment.Create(Studio, order.Id, Client, providerOrderRef, amount, "class");
        payment.Accept("cash", Now);
        _rows.Add(payment);
        await Task.CompletedTask;
    }

    private Task OpenAsync(Order order, DateTimeOffset? payBy = null) =>
        SendAsync(
            new OrderCreatedPaymentAwaitingActionItemHandler(new CreateActionItemHandler(Items()), _time, _orders),
            new OrderCreated(Studio, order.Id, Client, order.CurrentSubjectRef, order.AmountDueKopecks, "class", Now, payBy));

    [Fact]
    public async Task ABookingOrderThatOwesMoney_GivesTheSpaceAnItem_WithTheDeadline()
    {
        var order = await SeedOrderAsync();

        await OpenAsync(order, payBy: Now.AddDays(2));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.PaymentAwaiting, item.Type);
        Assert.Equal(ActionItemSubjectKind.Booking, item.SubjectKind);
        Assert.Equal(_booking, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).ToString(), item.RecipientRef);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(Now.AddDays(2), item.DeadlineUtc);
        Assert.True(item.IsVisibleAt(Now));
    }

    [Fact]
    public async Task WithNoPayBy_TheItemHasNoDeadline_AnUnpaidBookingIsStillWorthChasing()
    {
        var order = await SeedOrderAsync();

        await OpenAsync(order);

        Assert.Null(Assert.Single(await AllAsync()).DeadlineUtc);
    }

    [Fact]
    public async Task AFreeClass_AMembershipPurchase_AndAShopOrder_RaiseNothing()
    {
        var free = await SeedOrderAsync(amount: 0);
        await OpenAsync(free);
        var membership = Order.Create(Studio, ConnectionOwner.Studio(Studio), Client, $"membership-{Guid.NewGuid()}", 50000, "pass", Now);
        await OpenAsync(membership);

        Assert.Empty(await AllAsync());
    }

    // #11704 (INV-PAY-040, D52-X47) — a renter's class: the order owes a practitioner, so the row is theirs and the space has nobody to chase.
    [Fact]
    public async Task AnOrderOwedToAPractitioner_GivesThemTheItem_AndTheSpaceNothing()
    {
        var teacher = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var order = await SeedOrderAsync(payee: ConnectionOwner.Practitioner(teacher));

        await OpenAsync(order, payBy: Now.AddDays(2));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.PaymentAwaiting, item.Type);
        Assert.Equal(_booking, item.SubjectId);
        Assert.Equal(PractitionerMoney.RecipientOf(Studio, teacher).ToString(), item.RecipientRef);
        Assert.NotEqual(ActionItemRecipient.ForSpace(Studio).ToString(), item.RecipientRef);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(Now.AddDays(2), item.DeadlineUtc);

        await AcceptAsync(order, 30000, order.CurrentSubjectRef);
        await SendAsync(
            new PaymentAcceptedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentAccepted(Studio, _rows[0].Id, order.CurrentSubjectRef, "cash", Now, null, teacher));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #12371 — a retried delivery that runs after the void was handled would otherwise leave an item nothing closes.
    [Fact]
    public async Task AnOrderCreatedDeliveredAfterItsVoid_RaisesNothing()
    {
        var order = await SeedOrderAsync();
        order.Void([], "booking.cancelled", Now);

        await OpenAsync(order);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARedeliveredOrderCreated_LeavesOneItem()
    {
        var order = await SeedOrderAsync();
        await OpenAsync(order);
        await OpenAsync(order);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task APaymentThatSettlesTheOrder_ClosesTheItemAsDone()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        await AcceptAsync(order, 30000, BookingPaymentOrderId.For(_booking));

        await SendAsync(new PaymentAcceptedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentAccepted(Studio, PaymentId.New(), BookingPaymentOrderId.For(_booking), "cash", Now, null));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
    }

    [Fact]
    public async Task APaymentCompleted_ClosesItToo_EvenOnASecondAttemptsReference()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        await AcceptAsync(order, 30000, BookingPaymentOrderId.For(_booking) + ":retry:ab12");

        await SendAsync(new PaymentCompletedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentCompleted(Studio, PaymentId.New(), BookingPaymentOrderId.For(_booking) + ":retry:ab12", Now));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #11179 — the owner's incident: the first card was refused, the student paid with another. LiqPay lets the same checkout be paid again after a refusal, so the success
    // arrives on the SAME payment row, which is Failed by then. Inside the grace window it is an ordinary success (#10908): the row reopens and completes, PaymentCompleted
    // is raised, and the item must close.
    [Fact]
    public async Task ACardRefusedThenAnotherCardPaidOnTheSameCheckout_InsideTheGrace_ClosesTheItem()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        var reference = BookingPaymentOrderId.For(_booking);
        var payment = Payment.Create(Studio, order.Id, Client, reference, 30000, "class");
        payment.MarkFailed("err_card_declined", "first card", Now);
        _rows.Add(payment);
        payment.ClearDomainEvents();

        Assert.True(payment.MarkCompletedByLiqPayAfterFailure("second card", Now.AddMinutes(4)));
        var completed = Assert.Single(payment.DomainEvents.OfType<PaymentCompleted>());

        await SendAsync(new PaymentCompletedPaymentAwaitingActionItemHandler(Resolver()), completed);

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // The same story with the second card on a NEW attempt (a ":retry:" reference, its own row) while the refused row stays Failed.
    [Fact]
    public async Task ACardRefusedThenAnotherCardOnANewAttempt_ClosesTheItem()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        var refused = Payment.Create(Studio, order.Id, Client, BookingPaymentOrderId.For(_booking), 30000, "class");
        refused.MarkFailed("err_card_declined", "first card", Now);
        _rows.Add(refused);
        var retryRef = BookingPaymentOrderId.For(_booking) + ":retry:ab12";
        var second = Payment.Create(Studio, order.Id, Client, retryRef, 30000, "class");
        second.MarkCompleted("second card", Now.AddMinutes(3));
        _rows.Add(second);

        await SendAsync(new PaymentCompletedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentCompleted(Studio, second.Id, retryRef, Now.AddMinutes(3)));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #11179 — the three early returns of the resolver used to be silent; a payment that leaves an item open now says why.
    [Fact]
    public async Task APaymentThatNamesABookingNoOrderCarries_IsWarnedAbout_AndLeavesTheItem()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        var other = Guid.NewGuid();

        await SendAsync(new PaymentCompletedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentCompleted(Studio, PaymentId.New(), BookingPaymentOrderId.For(other), Now));

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
        var entry = Assert.Single(_log.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(other.ToString(), entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APartPayment_LeavesTheItem_AndSaysHowMuchIsStillOwed()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        await AcceptAsync(order, 10000, BookingPaymentOrderId.For(_booking));

        await SendAsync(new PaymentAcceptedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentAccepted(Studio, PaymentId.New(), BookingPaymentOrderId.For(_booking), "cash", Now, null));

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
        var entry = Assert.Single(_log.Entries, e => e.Level == LogLevel.Information);
        Assert.Contains("20000", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(_log.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task AReferenceThatIsNotABookings_IsNotWarnedAbout()
    {
        await SendAsync(new PaymentCompletedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentCompleted(Studio, PaymentId.New(), "membership-" + Guid.NewGuid(), Now));

        Assert.DoesNotContain(_log.Entries, e => e.Level >= LogLevel.Information);
    }

    // #9159 - the online path: Payment.MarkCompletedByMonobank raises MonobankPaymentCompleted, not PaymentCompleted.
    [Fact]
    public async Task AMonobankPaymentCompleted_ClosesTheItem()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        await AcceptAsync(order, 30000, BookingPaymentOrderId.For(_booking));

        await SendAsync(new MonobankPaymentCompletedPaymentAwaitingActionItemHandler(Resolver()),
            new MonobankPaymentCompleted(Studio, PaymentId.New(), BookingPaymentOrderId.For(_booking), new MonobankInvoiceId("2610304utLnbUsxJm59v"), Now));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task APosChargeCompleted_ClosesTheItem()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        await AcceptAsync(order, 30000, BookingPaymentOrderId.For(_booking));

        await SendAsync(new PosChargeCompletedPaymentAwaitingActionItemHandler(Resolver()),
            new PosChargeCompleted(Studio, PaymentId.New(), BookingPaymentOrderId.For(_booking), Now));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // A deposit is money that landed, and still not the whole of what is owed.
    [Fact]
    public async Task APartPayment_LeavesTheItemOpen()
    {
        var order = await SeedOrderAsync(30000);
        await OpenAsync(order);
        await AcceptAsync(order, 10000, BookingPaymentOrderId.For(_booking));

        await SendAsync(new PaymentAcceptedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentAccepted(Studio, PaymentId.New(), BookingPaymentOrderId.For(_booking), "cash", Now, null));

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AVoidedOrder_ClosesTheItemAsExpired()
    {
        var order = await SeedOrderAsync();
        await OpenAsync(order);

        await SendAsync(new OrderVoidedPaymentAwaitingActionItemHandler(Resolver(), _orders),
            new OrderVoided(Studio, order.Id, "booking_cancelled", Now));

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AnEventForAnotherBooking_LeavesThisItemAlone()
    {
        var order = await SeedOrderAsync();
        await OpenAsync(order);

        await SendAsync(new PaymentAcceptedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentAccepted(Studio, PaymentId.New(), BookingPaymentOrderId.For(Guid.NewGuid()), "cash", Now, null));

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AnEventThatIsNotForABooking_IsIgnored()
    {
        var order = await SeedOrderAsync();
        await OpenAsync(order);

        await SendAsync(new PaymentAcceptedPaymentAwaitingActionItemHandler(Resolver()),
            new PaymentAccepted(Studio, PaymentId.New(), $"membership-{Guid.NewGuid()}", "cash", Now, null));

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
    {
        public List<Entry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add(new Entry(logLevel, formatter(state, exception)));
    }

    private sealed record Entry(LogLevel Level, string Message);
}
