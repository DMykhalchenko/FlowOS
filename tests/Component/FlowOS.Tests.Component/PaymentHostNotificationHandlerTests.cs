using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #3872 — the money leg of epic #3647. The fan-out is the thing under test: a studio told about card
// payments and silently not about cash keeps a picture that is wrong rather than incomplete, so there is a
// case per settlement event and it asserts the SAME outcome for all four. The rest is the two suppressions
// that would otherwise state something false (a comp is not money; a settlement on a voided order is money
// owed back) and the host-resolver failure branch.
public sealed class PaymentHostNotificationHandlerTests
{
    private sealed record Built(
        PaymentHostNotificationHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey,
            IReadOnlyDictionary<string, string> Parameters)> Attempted);

    // Public because [Theory] InlineData carries it into a public test method signature.
    public enum Route { Card, Monobank, Pos, Cash }

    private static string EventTypeFor(Route route) => route switch
    {
        Route.Card => "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
        Route.Monobank => "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted",
        Route.Pos => "FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted",
        Route.Cash => "FlowOS.Modules.Payments.Domain.Events.PaymentAccepted",
        _ => throw new ArgumentOutOfRangeException(nameof(route)),
    };

    private static Built Build(
        Route route,
        Payment? payment,
        Order? order,
        PlatformActorId? host,
        bool telegramBound = true,
        Booking? booking = null,
        ScheduleSlot? slot = null)
    {
        var attempted = new List<(NotificationChannel, string, string, string, IReadOnlyDictionary<string, string>)>();

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(payment));

        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(order));

        var hostResolver = Substitute.For<ITenantHostResolver>();
        hostResolver.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(host));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(),
            Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.Channel, request.RecipientRef, request.TemplateKey, request.CorrelationKey, request.Parameters));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var reachability = HostReachability.For(
            order is { Payee.Kind: ConnectionOwnerKind.Practitioner } ? new PlatformActorId(order.Payee.Id) : host, telegramBound);

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Client?>(null));

        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(Arg.Any<BookingBookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(booking));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(slot));

        var push = new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance);

        PaymentHostNotificationHandler handler = route switch
        {
            Route.Card => new PaymentCompletedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients, bookings, slots, push,
                NullLogger<PaymentCompletedHostNotificationHandler>.Instance),
            Route.Monobank => new MonobankPaymentCompletedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients, bookings, slots, push,
                NullLogger<MonobankPaymentCompletedHostNotificationHandler>.Instance),
            Route.Pos => new PosChargeCompletedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients, bookings, slots, push,
                NullLogger<PosChargeCompletedHostNotificationHandler>.Instance),
            Route.Cash => new PaymentAcceptedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients, bookings, slots, push,
                NullLogger<PaymentAcceptedHostNotificationHandler>.Instance),
            _ => throw new ArgumentOutOfRangeException(nameof(route)),
        };

        return new Built(handler, attempted);
    }

    private static OutboxMessage ASettlementMessage(Route route, TenantId tenantId, Guid paymentId) =>
        OutboxMessage.For(
            tenantId,
            EventTypeFor(route),
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = tenantId.Value },
                PaymentId = new { Value = paymentId },
                OrderId = "order-ref",
                OccurredAt = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    private static Order AnOrder(TenantId tenantId) =>
        Order.Create(tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", DateTimeOffset.UtcNow);

    private static Payment ASettledPayment(TenantId tenantId, Order order, Route route)
    {
        var payment = APayment(tenantId, order, KindFor(route));

        if (route is Route.Cash)
            payment.Accept("cash", DateTimeOffset.UtcNow);
        else
            payment.MarkCompleted("callback", DateTimeOffset.UtcNow);

        return payment;
    }

    private static Payment APayment(TenantId tenantId, Order order, SettlementKind kind) =>
        Payment.Create(
            tenantId, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()),
            Guid.NewGuid().ToString(), 50000, "Yoga class", kind);

    private static Payment ASettledPaymentWithDisplayName(TenantId tenantId, Order order, Route route, string clientDisplayName)
    {
        var payment = Payment.Create(
            tenantId, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()),
            Guid.NewGuid().ToString(), 50000, "Yoga class", KindFor(route), clientDisplayName);

        if (route is Route.Cash)
            payment.Accept("cash", DateTimeOffset.UtcNow);
        else
            payment.MarkCompleted("callback", DateTimeOffset.UtcNow);

        return payment;
    }

    private static SettlementKind KindFor(Route route) =>
        route is Route.Cash ? SettlementKind.Cash : SettlementKind.Charge;

    // The fan-out itself. Four events, one outcome — this is the assertion the issue's "a partial fan-out
    // is explicitly a defect, not an increment" turns into a test.
    [Theory]
    [InlineData(Route.Card)]
    [InlineData(Route.Monobank)]
    [InlineData(Route.Pos)]
    [InlineData(Route.Cash)]
    public async Task HandleAsync_EverySettlementRoute_NotifiesTheHostOnBothChannels(Route route)
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var order = AnOrder(tenantId);
        var payment = ASettledPayment(tenantId, order, route);

        var built = Build(route, payment, order, actorId);

        await built.Handler.HandleAsync(
            ASettlementMessage(route, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(built.Attempted, a => Assert.Equal("payment.host_received", a.TemplateKey));
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Telegram);
    }

    // #3893 — the whole point of the gate: a host who has never connected Telegram gets NO Telegram row,
    // rather than one that fails `recipient_not_resolved` three retries deep. Measured 4-of-4 on staging
    // before this existed.
    [Fact]
    public async Task HandleAsync_HostWithNoTelegramBinding_RequestsEmailOnly()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettledPayment(tenantId, order, Route.Card);

        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()), telegramBound: false);

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        // Email is never gated — a host who has connected nothing must still hear about their money.
        var only = Assert.Single(built.Attempted);
        Assert.Equal(NotificationChannel.Email, only.Channel);
    }

    // The correlation key is what makes a redelivered outbox message collide with the row the first attempt
    // wrote instead of sending a second message. It must be the PAYMENT, not the outbox message.
    [Fact]
    public async Task HandleAsync_CorrelatesOnThePaymentId()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettledPayment(tenantId, order, Route.Card);

        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.All(built.Attempted, a => Assert.Equal(payment.Id.Value.ToString(), a.CorrelationKey));
    }

    // A comp settles the order with nothing changing hands. "You were paid" is then untrue, and it is the
    // host's own action echoed back at them.
    [Theory]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    public async Task HandleAsync_MoneyThatNeverMoved_NotifiesNobody(SettlementKind kind)
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, kind);
        payment.Accept("comp", DateTimeOffset.UtcNow);

        var built = Build(Route.Cash, payment, order, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Cash, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // Money landing on a voided order is owed straight back (#3699/#3821). Announcing it as income states
    // the opposite of what happened.
    [Fact]
    public async Task HandleAsync_SettlementAgainstAVoidedOrder_NotifiesNobody()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        order.Void([], "cancelled", DateTimeOffset.UtcNow);
        var payment = ASettledPayment(tenantId, order, Route.Card);

        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // A studio with no Host account has nobody to notify. That is a configuration state, not an error in
    // handling the event — it must not throw, because a throwing outbox handler jams its row's retries and
    // (registration order being what it is) blocks nothing here only by luck.
    [Fact]
    public async Task HandleAsync_NoHostAccount_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettledPayment(tenantId, order, Route.Card);

        var built = Build(Route.Card, payment, order, host: null);

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // The control for every "notifies nobody" fact above: the harness must be able to SEE a notification.
    // Without this, deleting the recording substitute leaves all four suppression tests green.
    [Fact]
    public async Task Harness_RecordsANotification_WhenNothingSuppressesIt()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettledPayment(tenantId, order, Route.Card);

        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
    }

    // #3890 — the payer's name (from Payment.ClientDisplayName) and the formatted amount flow through as
    // request-time Parameters, the same dict for every channel of the one raise.
    [Fact]
    public async Task HandleAsync_PaymentWithClientDisplayName_ParametersCarryNameAndFormattedPrice()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettledPaymentWithDisplayName(tenantId, order, Route.Card, "Олена Коваль");

        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
        Assert.All(built.Attempted, a => Assert.Equal("Олена Коваль", a.Parameters["Name"]));
        Assert.All(built.Attempted, a => Assert.Equal("500\u00A0₴", a.Parameters["Price"]));
    }

    // A payment the repository cannot find must not throw either — the row may have been purged, and an
    // exception here poisons the outbox message after five attempts.
    [Fact]
    public async Task HandleAsync_UnknownPayment_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();

        var built = Build(Route.Card, payment: null, order: null, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // A fixed instant far enough ahead that the slot is never in the past.
    private static readonly DateTimeOffset ClassStart = new(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);

    private static ScheduleSlot AFutureSlot(TenantId tenantId, string title)
    {
        var start = ClassStart;
        return ScheduleSlot.Create(tenantId, title, new TimeRange(start, start.AddHours(1)), capacity: 10, discipline: "yoga", HallId.New(), null);
    }

    private static Booking ABookingOf(TenantId tenantId, ScheduleSlot slot) =>
        Booking.Create(
            tenantId, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slot.Id.Value),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: ClassStart, nowUtc: ClassStart.AddDays(-2));

    // D52-E8 / #10171: the payment detail's «Заняття» row and its main key «До заняття» need the class, and the event carries none — it is reached through the order's booking.
    [Fact]
    public async Task HandleAsync_PaymentForAClassBooking_ParametersNameTheClassAndOpenTheHostsBooking()
    {
        var tenantId = TenantId.New();
        var slot = AFutureSlot(tenantId, "Ранкова хатха");
        var booking = ABookingOf(tenantId, slot);
        var order = Order.Create(tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(Guid.NewGuid()), BookingPaymentOrderId.For(booking.Id.Value), 50000, "Yoga class", ClassStart.AddDays(-2));
        var payment = ASettledPayment(tenantId, order, Route.Card);
        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()), booking: booking, slot: slot);

        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, payment.Id.Value), default);

        var parameters = built.Attempted[0].Parameters;
        Assert.Equal("Ранкова хатха", parameters["ClassName"]);
        Assert.Equal(
            NotificationTarget.ForBookingHost(BookingHostRecipientKind.TenantHost, slot.Id.Value),
            parameters[NotificationParameterKeys.TargetRoute]);
    }

    // #11704 — a renter's class in the studio's hall: the order carries the studio's tenant and names the practitioner as payee. They are told, the studio is not, and the key opens the class itself.
    [Theory]
    [InlineData(Route.Card)]
    [InlineData(Route.Monobank)]
    [InlineData(Route.Pos)]
    [InlineData(Route.Cash)]
    public async Task HandleAsync_APractitionersOrder_TellsThem_AndNotTheStudio(Route route)
    {
        var tenantId = TenantId.New();
        var teacher = new PlatformActorId(Guid.NewGuid());
        var slot = AFutureSlot(tenantId, "Ранкова хатха");
        var booking = ABookingOf(tenantId, slot);
        var order = Order.Create(tenantId, ConnectionOwner.Practitioner(teacher), PaymentClientId.ForCrmClient(Guid.NewGuid()), BookingPaymentOrderId.For(booking.Id.Value), 50000, "Yoga class", ClassStart.AddDays(-2));
        var payment = ASettledPayment(tenantId, order, route);
        var built = Build(route, payment, order, new PlatformActorId(Guid.NewGuid()), booking: booking, slot: slot);

        await built.Handler.HandleAsync(ASettlementMessage(route, tenantId, payment.Id.Value), default);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{teacher.Value}", a.RecipientRef));
        Assert.Equal(
            NotificationTarget.ForBookingHost(BookingHostRecipientKind.LinkedInstructor, slot.Id.Value),
            built.Attempted[0].Parameters[NotificationParameterKeys.TargetRoute]);
    }

    // The control: an order that is not a booking's (a membership, a shop order — here the harness's own «booking-1», which is no id) carries no class, and the row keeps the key «Відкрити».
    [Fact]
    public async Task HandleAsync_PaymentForAnOrderWithNoBooking_CarriesNoClassAndNoTarget()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettledPayment(tenantId, order, Route.Card);
        var built = Build(Route.Card, payment, order, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, payment.Id.Value), default);

        var parameters = built.Attempted[0].Parameters;
        Assert.False(parameters.ContainsKey("ClassName"));
        Assert.False(parameters.ContainsKey(NotificationParameterKeys.TargetRoute));
    }
}
