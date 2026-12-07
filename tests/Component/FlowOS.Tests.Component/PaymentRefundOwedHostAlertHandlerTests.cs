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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #5886 — none of these three events had a consumer at all before this: PaymentRefundOwed (booking
// cancellation / order voided), MonobankPaymentSettledAfterFailure and LiqPayPaymentSettledAfterFailure
// (a late success on either rail after the row was already marked Failed). The fan-out is the thing under
// test, same reasoning as PaymentHostNotificationHandlerTests: a host told about SOME refund-owed routes
// and silently not others keeps a picture that is wrong rather than incomplete.
public sealed class PaymentRefundOwedHostAlertHandlerTests
{
    private sealed record Built(
        PaymentRefundOwedHostAlertHandler Handler,
        List<(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey,
            IReadOnlyDictionary<string, string> Parameters)> Attempted);

    // Public because [Theory] InlineData carries it into a public test method signature.
    public enum Route { BookingCancellation, MonobankLateSuccess, LiqPayLateSuccess }

    private static string EventTypeFor(Route route) => route switch
    {
        Route.BookingCancellation => "FlowOS.Modules.Payments.Domain.Events.PaymentRefundOwed",
        Route.MonobankLateSuccess => "FlowOS.Modules.Payments.Domain.Events.MonobankPaymentSettledAfterFailure",
        Route.LiqPayLateSuccess => "FlowOS.Modules.Payments.Domain.Events.LiqPayPaymentSettledAfterFailure",
        _ => throw new ArgumentOutOfRangeException(nameof(route)),
    };

    // teacher: the order's payee is this practitioner (a renter's class in the studio's hall); without one the order is the studio's.
    private static Built Build(Route route, Payment? payment, PlatformActorId? host, bool telegramBound = true, PlatformActorId? teacher = null,
        bool emailOn = true, ILogger<PaymentRefundOwedNotificationHandler>? logger = null)
    {
        var attempted = new List<(NotificationChannel, string, string, string, IReadOnlyDictionary<string, string>)>();

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(payment));

        var orders = Substitute.For<IOrderRepository>();
        if (payment is not null)
        {
            var payee = teacher is { } practitioner ? ConnectionOwner.Practitioner(practitioner) : ConnectionOwner.Studio(payment.TenantId);
            var order = Order.Create(payment.TenantId, payee, PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero));
            orders.FindAsync(payment.OrderId, payment.TenantId, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
        }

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
            emailOn ? ExplicitEmailOptIn.Preferences() : Substitute.For<INotificationPreferenceRepository>(),
            emailOn ? ExplicitEmailOptIn.PlatformPreferences() : Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        var reachability = HostReachability.For(teacher ?? host, telegramBound);

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Client?>(null));

        PaymentRefundOwedHostAlertHandler handler = route switch
        {
            Route.BookingCancellation => new PaymentRefundOwedNotificationHandler(
                payments, orders, hostResolver, reachability, request, clients, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                logger ?? NullLogger<PaymentRefundOwedNotificationHandler>.Instance),
            Route.MonobankLateSuccess => new MonobankPaymentSettledAfterFailureHostAlertHandler(
                payments, orders, hostResolver, reachability, request, clients, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                NullLogger<MonobankPaymentSettledAfterFailureHostAlertHandler>.Instance),
            Route.LiqPayLateSuccess => new LiqPayPaymentSettledAfterFailureHostAlertHandler(
                payments, orders, hostResolver, reachability, request, clients, new HostPushRequester(request, Substitute.For<IPushSubscriptionRepository>(), TimeProvider.System, NullLogger<HostPushRequester>.Instance),
                NullLogger<LiqPayPaymentSettledAfterFailureHostAlertHandler>.Instance),
            _ => throw new ArgumentOutOfRangeException(nameof(route)),
        };

        return new Built(handler, attempted);
    }

    private static OutboxMessage ARefundOwedMessage(Route route, TenantId tenantId, Guid paymentId) =>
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

    private static Payment ARefundOwedPayment(TenantId tenantId, Route route, string? clientDisplayName = null)
    {
        var payment = Payment.Create(
            tenantId, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            Guid.NewGuid().ToString(), 50000, "Yoga class", clientDisplayName: clientDisplayName);

        var now = DateTimeOffset.UtcNow;
        switch (route)
        {
            case Route.BookingCancellation:
                payment.MarkCompleted("callback", now);
                payment.MarkRefundOwed(RefundOwedReason.BookingCancelled, now);
                break;
            case Route.MonobankLateSuccess:
                payment.AttachMonobankInvoice(new MonobankInvoiceId($"inv_{Guid.NewGuid():N}"), "https://pay.monobank.ua/x", now);
                payment.MarkFailedByMonobank("mono.decline", "{}", now);
                payment.LapseAfterFailure(now);
                payment.MarkCompletedByMonobankAfterFailure("{}", now);
                break;
            case Route.LiqPayLateSuccess:
                payment.MarkFailed("liqpay.decline", "{}", now);
                payment.LapseAfterFailure(now);
                payment.MarkCompletedByLiqPayAfterFailure("{}", now);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(route));
        }

        return payment;
    }

    // The fan-out itself. Three events, one outcome.
    [Theory]
    [InlineData(Route.BookingCancellation)]
    [InlineData(Route.MonobankLateSuccess)]
    [InlineData(Route.LiqPayLateSuccess)]
    public async Task HandleAsync_EveryRoute_NotifiesTheHostOnEveryChannel(Route route)
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var payment = ARefundOwedPayment(tenantId, route);

        var built = Build(route, payment, actorId);

        await built.Handler.HandleAsync(
            ARefundOwedMessage(route, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Equal(3, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(built.Attempted, a => Assert.Equal("payment.host_refund_owed", a.TemplateKey));
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.Telegram);
        Assert.Contains(built.Attempted, a => a.Channel == NotificationChannel.InApp);
    }

    // #11704 — a practitioner payee owes it back: they are told on every route and the studio is not, whether or not the studio has a host account.
    [Theory]
    [InlineData(Route.BookingCancellation, true)]
    [InlineData(Route.MonobankLateSuccess, true)]
    [InlineData(Route.LiqPayLateSuccess, true)]
    [InlineData(Route.BookingCancellation, false)]
    public async Task HandleAsync_APractitionersOrder_TellsThem_AndNotTheStudio(Route route, bool studioHasHost)
    {
        var tenantId = TenantId.New();
        var teacher = new PlatformActorId(Guid.NewGuid());
        var payment = ARefundOwedPayment(tenantId, route);

        var built = Build(route, payment, studioHasHost ? new PlatformActorId(Guid.NewGuid()) : null, teacher: teacher);

        await built.Handler.HandleAsync(ARefundOwedMessage(route, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Equal(3, built.Attempted.Count);
        Assert.All(built.Attempted, a => Assert.Equal($"actor:{teacher.Value}", a.RecipientRef));
    }

    // #7486 layer 8d — «Повернути одну» marks the payment owed back under the host's own hands and opens the refund sheet at once: a message that a refund is owed would only repeat it.
    [Fact]
    public async Task HandleAsync_AMergeDuplicateRefund_NotifiesNobody()
    {
        var tenantId = TenantId.New();
        var payment = Payment.Create(tenantId, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, "Yoga class");
        var settledAt = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        payment.MarkCompleted("callback", settledAt);
        payment.MarkRefundOwed(RefundOwedReason.MergeDuplicate, settledAt.AddMinutes(5));

        var built = Build(Route.BookingCancellation, payment, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_HostWithNoTelegramBinding_RequestsNoTelegram()
    {
        var tenantId = TenantId.New();
        var payment = ARefundOwedPayment(tenantId, Route.BookingCancellation);

        var built = Build(Route.BookingCancellation, payment, new PlatformActorId(Guid.NewGuid()), telegramBound: false);

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Equal([NotificationChannel.Email, NotificationChannel.InApp], built.Attempted.Select(a => a.Channel));
    }

    [Fact]
    public async Task HandleAsync_CorrelatesOnThePaymentId()
    {
        var tenantId = TenantId.New();
        var payment = ARefundOwedPayment(tenantId, Route.BookingCancellation);

        var built = Build(Route.BookingCancellation, payment, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.All(built.Attempted, a => Assert.Equal(payment.Id.Value.ToString(), a.CorrelationKey));
    }

    // Re-reads the CURRENT status rather than trusting the event: a replay arriving after the studio
    // already refunded the payer must not tell them, again, that they owe money they no longer hold.
    [Fact]
    public async Task HandleAsync_PaymentAlreadyRefunded_NotifiesNobody()
    {
        var tenantId = TenantId.New();
        var payment = ARefundOwedPayment(tenantId, Route.BookingCancellation);
        payment.MarkRefunded("refunded to the payer", DateTimeOffset.UtcNow);

        var built = Build(Route.BookingCancellation, payment, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_NoHostAccount_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var payment = ARefundOwedPayment(tenantId, Route.BookingCancellation);

        var built = Build(Route.BookingCancellation, payment, host: null);

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    [Fact]
    public async Task HandleAsync_UnknownPayment_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();

        var built = Build(Route.BookingCancellation, payment: null, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Empty(built.Attempted);
    }

    // #3890-style parameters: the payer's name and the formatted amount flow through as request-time
    // Parameters, the same dict for every channel of the one raise.
    [Fact]
    public async Task HandleAsync_PaymentWithClientDisplayName_ParametersCarryNameAndFormattedPrice()
    {
        var tenantId = TenantId.New();
        var payment = ARefundOwedPayment(tenantId, Route.BookingCancellation, clientDisplayName: "Олена Коваль");

        var built = Build(Route.BookingCancellation, payment, new PlatformActorId(Guid.NewGuid()));

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        Assert.NotEmpty(built.Attempted);
        Assert.All(built.Attempted, a => Assert.Equal("Олена Коваль", a.Parameters["Name"]));
        Assert.All(built.Attempted, a => Assert.Equal("500\u00A0₴", a.Parameters["Price"]));
    }

    // #12318 — a host who never switched the letter on (DEC-336) and has no Telegram is still told, in «Вхідні», and nothing pages.
    [Fact]
    public async Task WithNoLetterAndNoTelegram_ThePayeeIsStillTold_InTheInbox()
    {
        var tenantId = TenantId.New();
        var payment = ARefundOwedPayment(tenantId, Route.BookingCancellation);
        var host = new PlatformActorId(Guid.NewGuid());
        var logger = new ErrorCounter();
        var built = Build(Route.BookingCancellation, payment, host, telegramBound: false, emailOn: false, logger: logger);

        await built.Handler.HandleAsync(
            ARefundOwedMessage(Route.BookingCancellation, tenantId, payment.Id.Value), CancellationToken.None);

        var told = Assert.Single(built.Attempted);
        Assert.Equal(NotificationChannel.InApp, told.Channel);
        Assert.Equal($"actor:{host.Value}", told.RecipientRef);
        Assert.Equal(0, logger.Errors);
    }

    private sealed class ErrorCounter : ILogger<PaymentRefundOwedNotificationHandler>
    {
        public int Errors { get; private set; }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
                Errors++;
        }
    }
}
