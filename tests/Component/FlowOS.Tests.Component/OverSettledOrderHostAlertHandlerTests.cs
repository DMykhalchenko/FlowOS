using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Notifications;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3782 — the third known path (retry-window double checkout, POS/offline overlap, reschedule
// double-settlement) all resolve to the same fact: a settlement just landed and the order's OWN balance
// is now negative. The fan-out over the four settlement events mirrors PaymentHostNotificationHandlerTests
// for the same reason — there is no single "a settlement landed" event.
public sealed class OverSettledOrderHostAlertHandlerTests : IDisposable
{
    private readonly NotificationsDbContext _items = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _items.Dispose();

    private sealed record Built(
        OverSettledOrderHostAlertHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey,
            IReadOnlyDictionary<string, string> Parameters)> Attempted);

    public enum Route { Card, Monobank, Pos, Cash }

    private static string EventTypeFor(Route route) => route switch
    {
        Route.Card => "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
        Route.Monobank => "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted",
        Route.Pos => "FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted",
        Route.Cash => "FlowOS.Modules.Payments.Domain.Events.PaymentAccepted",
        _ => throw new ArgumentOutOfRangeException(nameof(route)),
    };

    private Built Build(
        Route route,
        Payment? payment,
        Order? order,
        IReadOnlyList<Payment> settlements,
        PlatformActorId? host)
    {
        var attempted = new List<(NotificationChannel, string, string, string, IReadOnlyDictionary<string, string>)>();

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(payment));
        payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(settlements);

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

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Client?>(null));

        var actionItems = new OverSettledOrderActionItemWriter(new CreateActionItemHandler(new ActionItemRepository(_items)), TimeProvider.System);

        OverSettledOrderHostAlertHandler handler = route switch
        {
            Route.Card => new OverSettledOrderOnPaymentCompletedHandler(
                payments, orders, hostResolver, request, clients, actionItems, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                NullLogger<OverSettledOrderOnPaymentCompletedHandler>.Instance),
            Route.Monobank => new OverSettledOrderOnMonobankPaymentCompletedHandler(
                payments, orders, hostResolver, request, clients, actionItems, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                NullLogger<OverSettledOrderOnMonobankPaymentCompletedHandler>.Instance),
            Route.Pos => new OverSettledOrderOnPosChargeCompletedHandler(
                payments, orders, hostResolver, request, clients, actionItems, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                NullLogger<OverSettledOrderOnPosChargeCompletedHandler>.Instance),
            Route.Cash => new OverSettledOrderOnPaymentAcceptedHandler(
                payments, orders, hostResolver, request, clients, actionItems, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                NullLogger<OverSettledOrderOnPaymentAcceptedHandler>.Instance),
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

    private static Payment ASettlement(TenantId tenantId, Order order, SettlementKind kind, long kopecks, bool cash)
    {
        var payment = Payment.Create(
            tenantId, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), kopecks, "Yoga class", kind);

        if (cash)
            payment.Accept("cash", DateTimeOffset.UtcNow);
        else
            payment.MarkCompleted("callback", DateTimeOffset.UtcNow);

        return payment;
    }

    private static bool IsCashRoute(Route route) => route is Route.Cash;

    // The fan-out: whichever of the four events lands the SECOND settlement that tips the order negative,
    // the studio is told — the retry-window path (#3655), a POS row on top of an online one, and a
    // reschedule double-settlement are all, by construction, one of these four events completing.
    [Theory]
    [InlineData(Route.Card)]
    [InlineData(Route.Monobank)]
    [InlineData(Route.Pos)]
    [InlineData(Route.Cash)]
    public async Task HandleAsync_SettlementLeavesOrderOverSettled_NotifiesTheHostOnBothChannels(Route route)
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, IsCashRoute(route) ? SettlementKind.Cash : SettlementKind.Charge, 50000, IsCashRoute(route));

        var built = Build(route, second, order, settlements: [first, second], actorId);

        await built.Handler.HandleAsync(
            ASettlementMessage(route, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(built.Attempted, a => Assert.Equal("payment.host_over_settled", a.TemplateKey));
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.InApp);
    }

    // #11704 — a practitioner payee holds the credit: they are told, the studio is not, and the row of «Потребує дії» is theirs, not the space's.
    [Theory]
    [InlineData(Route.Card)]
    [InlineData(Route.Monobank)]
    [InlineData(Route.Pos)]
    [InlineData(Route.Cash)]
    public async Task HandleAsync_APractitionersOverSettledOrder_TellsThem_AndTheRowIsTheirs(Route route)
    {
        var tenantId = TenantId.New();
        var teacher = new PlatformActorId(Guid.NewGuid());
        var order = Order.Create(tenantId, ConnectionOwner.Practitioner(teacher), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, IsCashRoute(route) ? SettlementKind.Cash : SettlementKind.Charge, 50000, IsCashRoute(route));

        var built = Build(route, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(ASettlementMessage(route, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Equal(2, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{teacher.Value}", a.RecipientRef));
        var row = Assert.Single(_items.ActionItems);
        Assert.Equal($"actor:{teacher.Value}", row.RecipientRef);
    }

    // The correlation key is the ORDER, not the payment that tipped it negative — this is a fact about the
    // order, and it must fire exactly once for that order regardless of which settlement triggers it.
    [Fact]
    public async Task HandleAsync_CorrelatesOnTheOrderId()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);

        var built = Build(Route.Card, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.All(built.Attempted, a => Assert.Equal(order.Id.Value.ToString(), a.CorrelationKey));
    }

    // The formatted credit — what's OVER the order's price, not the settlement total — flows through as
    // the Price parameter.
    [Fact]
    public async Task HandleAsync_ParametersCarryTheCreditAmount()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);

        var built = Build(Route.Card, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
        Assert.All(built.Attempted, a => Assert.Equal("500\u00A0₴", a.Parameters["Price"]));
    }

    // Order.OutstandingKopecks: a wholly unsettled or exactly-settled order is not a credit — the control
    // that keeps this handler from firing on every single settlement.
    [Fact]
    public async Task HandleAsync_ExactlySettledOrder_NotifiesNobody()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);

        var built = Build(Route.Card, payment, order, settlements: [payment], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // A voided order always reads 0 (Order.OutstandingKopecks), so a settlement that lands after a void
    // must never be reported as a credit.
    [Fact]
    public async Task HandleAsync_SettlementAgainstAVoidedOrder_NotifiesNobody()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        order.Void([], "cancelled", DateTimeOffset.UtcNow);

        var built = Build(Route.Card, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // A studio with no Host account has nobody to notify — a configuration state, not an error, and must
    // not throw (a throw here would poison the outbox row's retries).
    [Fact]
    public async Task HandleAsync_NoHostAccount_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);

        var built = Build(Route.Card, second, order, settlements: [first, second], host: null);

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // An unknown payment (row purged, or a race with deletion) must not throw either.
    [Fact]
    public async Task HandleAsync_UnknownPayment_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();

        var built = Build(Route.Card, payment: null, order: null, settlements: [], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ASettlementMessage(Route.Card, tenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    private Task<List<ActionItem>> OverSettledItemsAsync() => _items.ActionItems.AsNoTracking().ToListAsync();

    // #10937 H6 (board ActualHostOverpaid) — the notification is read once; the row of «Потребує дії» is what stays until the money is given back.
    [Theory]
    [InlineData(Route.Card)]
    [InlineData(Route.Monobank)]
    [InlineData(Route.Pos)]
    [InlineData(Route.Cash)]
    public async Task HandleAsync_SettlementLeavesOrderOverSettled_OpensOneItemForTheSpace_NamingTheOrder(Route route)
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, IsCashRoute(route) ? SettlementKind.Cash : SettlementKind.Charge, 50000, IsCashRoute(route));
        var built = Build(route, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(ASettlementMessage(route, tenantId, second.Id.Value), CancellationToken.None);

        var item = Assert.Single(await OverSettledItemsAsync());
        Assert.Equal(ActionItemType.OverSettled, item.Type);
        Assert.Equal(ActionItemSubjectKind.Order, item.SubjectKind);
        Assert.Equal(order.Id.Value, item.SubjectId);
        Assert.Equal(tenantId, item.TenantId);
        Assert.Equal(ActionItemRecipient.ForSpace(tenantId).Value, item.RecipientRef);
        Assert.Null(item.DeadlineUtc);
        Assert.True(item.IsOpen);
    }

    // At-least-once delivery, and a later settlement against the same order: one item per order, however many times the handler sees it.
    [Fact]
    public async Task HandleAsync_SameOrderTwice_IsStillOneItem()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var built = Build(Route.Card, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);
        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Single(await OverSettledItemsAsync());
    }

    // The item is the space's, not the host actor's: a studio with no notifiable host still has the money to give back.
    [Fact]
    public async Task HandleAsync_NoHostAccount_StillOpensTheItem()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var built = Build(Route.Card, second, order, settlements: [first, second], host: null);

        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
        Assert.Single(await OverSettledItemsAsync());
    }

    // The controls: an order that is exactly settled, or voided, holds no excess and gets no item.
    [Fact]
    public async Task HandleAsync_ExactlySettledOrder_OpensNoItem()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var built = Build(Route.Card, payment, order, settlements: [payment], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(await OverSettledItemsAsync());
    }

    [Fact]
    public async Task HandleAsync_SettlementAgainstAVoidedOrder_OpensNoItem()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var first = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        var second = ASettlement(tenantId, order, SettlementKind.Charge, 50000, cash: true);
        order.Void([], "cancelled", new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
        var built = Build(Route.Card, second, order, settlements: [first, second], new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(ASettlementMessage(Route.Card, tenantId, second.Id.Value), CancellationToken.None);

        Assert.Empty(await OverSettledItemsAsync());
    }
}
