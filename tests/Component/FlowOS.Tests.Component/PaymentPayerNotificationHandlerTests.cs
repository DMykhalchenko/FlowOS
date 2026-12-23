using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using System.Globalization;
using System.Resources;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #10568 — the payer's «Оплату отримано». Four settlement events, one outcome; a comp and a voided order say nothing; the flag holds it back.
public sealed class PaymentPayerNotificationHandlerTests
{
    public enum Route { Card, Monobank, Pos, Cash }

    private sealed record Built(PaymentPayerNotificationHandler Handler, List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey, IReadOnlyDictionary<string, string> Parameters)> Attempted);

    private static string EventTypeFor(Route route) => route switch
    {
        Route.Card => "FlowOS.Modules.Payments.Domain.Events.PaymentCompleted",
        Route.Monobank => "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted",
        Route.Pos => "FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted",
        _ => "FlowOS.Modules.Payments.Domain.Events.PaymentAccepted",
    };

    private static Built Build(Route route, Payment? payment, Order? order, bool flagOn = true)
    {
        var attempted = new List<(NotificationChannel, string, string, string, IReadOnlyDictionary<string, string>)>();

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(payment));
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(order));

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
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

        var bookings = Substitute.For<IBookingRepository>();
        var slots = Substitute.For<IScheduleSlotRepository>();
        var where = new ClassWhereLine(Substitute.For<FlowOS.Modules.Scheduling.Application.Queries.IHallRepository>(), Substitute.For<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>(), Substitute.For<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource>>());
        var studioTime = new StudioTime(new ConfigurationBuilder().Build());

        IReleaseFlagGate flags = flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.NotificationsPayerPaymentReceived) : new OffReleaseFlagGate();

        PaymentPayerNotificationHandler handler = route switch
        {
            Route.Card => new PaymentCompletedPayerNotificationHandler(payments, orders, request, bookings, slots, where, studioTime, flags, NullLogger<PaymentCompletedPayerNotificationHandler>.Instance),
            Route.Monobank => new MonobankPaymentCompletedPayerNotificationHandler(payments, orders, request, bookings, slots, where, studioTime, flags, NullLogger<MonobankPaymentCompletedPayerNotificationHandler>.Instance),
            Route.Pos => new PosChargeCompletedPayerNotificationHandler(payments, orders, request, bookings, slots, where, studioTime, flags, NullLogger<PosChargeCompletedPayerNotificationHandler>.Instance),
            _ => new PaymentAcceptedPayerNotificationHandler(payments, orders, request, bookings, slots, where, studioTime, flags, NullLogger<PaymentAcceptedPayerNotificationHandler>.Instance),
        };

        return new Built(handler, attempted);
    }

    private static OutboxMessage AMessage(Route route, TenantId tenantId, Guid paymentId) =>
        OutboxMessage.For(
            tenantId,
            EventTypeFor(route),
            JsonSerializer.Serialize(new { TenantId = new { Value = tenantId.Value }, PaymentId = new { Value = paymentId }, OrderId = "order-ref", OccurredAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero) }),
            new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));

    private static Order AnOrder(TenantId tenantId) =>
        Order.Create(tenantId, ConnectionOwner.Studio(tenantId), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));

    private static Payment APayment(TenantId tenantId, Order order, PaymentClientId payer, SettlementKind kind, bool settle)
    {
        var payment = Payment.Create(tenantId, order.Id, payer, Guid.NewGuid().ToString(), 50000, "Yoga class", kind);
        if (settle)
        {
            if (kind is SettlementKind.Charge)
                payment.MarkCompleted("callback", new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
            else
                payment.Accept("cash", new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero));
        }

        return payment;
    }

    [Theory]
    [InlineData(Route.Card)]
    [InlineData(Route.Monobank)]
    [InlineData(Route.Pos)]
    [InlineData(Route.Cash)]
    public async Task HandleAsync_EverySettlementRoute_WritesToThePayerByEmail(Route route)
    {
        var tenantId = TenantId.New();
        var clientId = Guid.NewGuid();
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, PaymentClientId.ForCrmClient(clientId), route is Route.Cash ? SettlementKind.Cash : SettlementKind.Charge, true);
        var built = Build(route, payment, order);

        await built.Handler.HandleAsync(AMessage(route, tenantId, payment.Id.Value), CancellationToken.None);

        var only = Assert.Single(built.Attempted);
        Assert.Equal(NotificationChannel.Email, only.Channel);
        Assert.Equal($"client:{clientId}", only.RecipientRef);
        Assert.Equal("payment.payer_received", only.TemplateKey);
        Assert.Equal(payment.Id.Value.ToString(), only.CorrelationKey);
        Assert.True(only.Parameters.ContainsKey("Price"));
    }

    [Fact]
    public async Task HandleAsync_PayerWhoIsAPerson_WritesToTheirAccount()
    {
        var tenantId = TenantId.New();
        var actor = new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid());
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, PaymentClientId.ForPlatformActor(actor), SettlementKind.Charge, true);
        var built = Build(Route.Card, payment, order);

        await built.Handler.HandleAsync(AMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Equal($"actor:{actor.Value}", Assert.Single(built.Attempted).RecipientRef);
    }

    [Fact]
    public async Task HandleAsync_FlagOff_SaysNothing()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), SettlementKind.Charge, true);
        var built = Build(Route.Card, payment, order, flagOn: false);

        await built.Handler.HandleAsync(AMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Theory]
    [InlineData(SettlementKind.Comp)]
    [InlineData(SettlementKind.WriteOff)]
    public async Task HandleAsync_MoneyThatNeverMoved_SaysNothing(SettlementKind kind)
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), kind, true);
        var built = Build(Route.Cash, payment, order);

        await built.Handler.HandleAsync(AMessage(Route.Cash, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_PaymentNotSettledNow_SaysNothing()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), SettlementKind.Charge, false);
        var built = Build(Route.Card, payment, order);

        await built.Handler.HandleAsync(AMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public void TheKey_IsTransactional_SoItCannotBeSwitchedOff()
    {
        var kind = FlowOS.Modules.Notifications.Domain.Taxonomy.NotificationTaxonomy.Classify("payment.payer_received");

        Assert.False(kind.IsOptOutable);
    }

    // DEC-337: the letter says in so many words that it is not a fiscal receipt, in uk and in en, on both of its bodies.
    [Theory]
    [InlineData("uk", "Це не фіскальний чек")]
    [InlineData("en", "This is not a fiscal receipt")]
    public void TheLetterBodies_SayItIsNotAFiscalReceipt(string culture, string sentence)
    {
        var resources = new ResourceManager("FlowOS.Web.Resources.Localization.SharedResource", typeof(FlowOS.Web.Localization.SharedResource).Assembly);
        var info = CultureInfo.GetCultureInfo(culture);

        Assert.Contains(sentence, resources.GetString("Email.payment.payer_received.Body", info));
        Assert.Contains(sentence, resources.GetString("Email.payment.payer_received.Body.Templated", info));
    }

    [Fact]
    public async Task HandleAsync_NamesTheOrderTheMomentAndTheNumberInTheDetails()
    {
        var tenantId = TenantId.New();
        var order = AnOrder(tenantId);
        var payment = APayment(tenantId, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), SettlementKind.Charge, true);
        var built = Build(Route.Card, payment, order);

        await built.Handler.HandleAsync(AMessage(Route.Card, tenantId, payment.Id.Value), CancellationToken.None);

        var parameters = Assert.Single(built.Attempted).Parameters;
        Assert.Equal("Yoga class", parameters["Item"]);
        Assert.Equal(order.Id.Value.ToString("N")[..8].ToUpperInvariant(), parameters["Number"]);
        Assert.False(string.IsNullOrWhiteSpace(parameters["When"]));
        Assert.False(parameters.ContainsKey("Where"));
    }
}
