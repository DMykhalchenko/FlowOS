using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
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
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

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
        bool telegramBound = true)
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
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var reachability = HostReachability.For(host, telegramBound);

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Client?>(null));

        PaymentHostNotificationHandler handler = route switch
        {
            Route.Card => new PaymentCompletedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients,
                NullLogger<PaymentCompletedHostNotificationHandler>.Instance),
            Route.Monobank => new MonobankPaymentCompletedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients,
                NullLogger<MonobankPaymentCompletedHostNotificationHandler>.Instance),
            Route.Pos => new PosChargeCompletedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients,
                NullLogger<PosChargeCompletedHostNotificationHandler>.Instance),
            Route.Cash => new PaymentAcceptedHostNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients,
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
}
