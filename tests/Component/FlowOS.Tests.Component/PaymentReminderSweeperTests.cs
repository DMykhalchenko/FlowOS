// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Notifications;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #5625 — the third of three reminders in epic #5591. Owner ruling (2026-09-14): the client who abandoned
// an online checkout is reminded once, 1h after the attempt (DEC-339 dropped the repeat before the class),
// then silence — the seat is not released automatically. Drives the sweeper directly (the PeriodicWorker is
// a thin timer around it), with a real RequestNotificationHandler over an in-memory unique-key store so the
// correlation-key dedup this sweep relies on for idempotency is exercised for real, not asserted about.
//
// The clock is moved by the SWEEP, not by backdating a Payment row: Payment.Create stamps CreatedAt from
// UtcNow and nothing may overwrite it (PaymentApplicationTests' own convention), so `SweepAsync` is called
// with a `now` computed as an offset from the row's real creation instant.
public sealed class PaymentReminderSweeperTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task AbandonedOverOneHour_FarFromClassStart_SendsTheAbandonedReminder()
    {
        var h = new Harness();
        var (payment, slotStart) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(PaymentReminderSweeper.AbandonedTemplateKey, only.TemplateKey);
        Assert.Equal($"client:{h.PayerClientId}", only.RecipientRef);
        Assert.Equal(payment.Id.Value.ToString(), only.CorrelationKey);
        Assert.Equal($"/me/event/{h.SlotId}", only.Parameters[NotificationParameterKeys.TargetRoute]);
        _ = slotStart;
    }

    // #14064 — the e-mail of this reminder is off until the person switches it on (DEC-336): its refusal must not take the push with it, and it is no fault to log.
    [Fact]
    public async Task EmailNotSwitchedOn_TheDeviceIsStillPushed_OnceAndWithoutAWarning()
    {
        var h = new Harness(emailSwitchedOn: false, payerHasADevice: true);
        var (payment, _) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);
        await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(85), CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(NotificationChannel.WebPush, h.Channels.Single());
        Assert.Equal(PaymentReminderSweeper.AbandonedTemplateKey, only.TemplateKey);
        Assert.Empty(h.Warnings);
    }

    [Fact]
    public async Task EmailNotSwitchedOn_NoDevice_NothingIsSentAndNothingIsLogged()
    {
        var h = new Harness(emailSwitchedOn: false);
        var (payment, _) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
        Assert.Empty(h.Warnings);
    }

    [Fact]
    public async Task LessThanOneHourOld_FarFromClassStart_RemindsNobody()
    {
        var h = new Harness();
        h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);
        var payment = h.Store.Single();

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(30), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task RepeatSweep_SendsNothingNew()
    {
        var h = new Harness();
        h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);
        var payment = h.Store.Single();

        await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);
        h.Attempted.Clear();

        // An hour later: the checkout is still abandoned, the payment already reminded.
        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(130), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task DeliveredReminder_DoesNotResendOnTheNextSweep()
    {
        // #5719 — measured live on staging: the first sweep's row is DELIVERED (Requested -> Sent) between
        // sweeps, unlike RepeatSweep_SendsNothingNew above, which never advances the row's
        // status and so cannot tell a fixed dedup from a broken one.
        var h = new Harness();
        h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);
        var payment = h.Store.Single();

        await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);
        h.MarkDelivered(PaymentReminderSweeper.AbandonedTemplateKey, payment.Id.Value.ToString());
        h.Attempted.Clear();

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(130), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task ClassApproaching_AfterTheOneReminder_SendsNoSecondOne()
    {
        // DEC-339 item 2 — one reminder of non-payment, without pressure: the old repeat 12h before the class is gone.
        var h = new Harness();
        var (payment, slotStart) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 20);

        await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);
        h.Attempted.Clear();

        var sent = await h.Sweeper.SweepAsync(slotStart.AddHours(-11), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task ClassStartsSoon_ButCheckoutStillFresh_RemindsNobody()
    {
        // #5809 — the reminder waits for AbandonedDelay to elapse even when the class starts soon,
        // just like the very first sweep after a fresh checkout for a far-off class does.
        var h = new Harness();
        var (payment, _) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 10);

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(15), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task ClassAlreadyStarted_RemindsNobody()
    {
        var h = new Harness();
        var (payment, slotStart) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 0.1);

        var sent = await h.Sweeper.SweepAsync(slotStart.AddHours(1), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task OrderAlreadySettledInCash_IsNotReminded()
    {
        var h = new Harness();
        var (payment, _) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 240);
        var order = h.Orders.Single();

        // The client paid at the desk while their online attempt sat Pending — SeatReleaseOnPayment
        // AbandonmentHandler reads the same signal for the same reason: the seat answers to the ORDER.
        var cash = Payment.Create(
            Tenant, order.Id, PaymentClientId.ForCrmClient(h.PayerClientId), "desk-" + Guid.NewGuid(),
            order.AmountDueKopecks, "Desk payment", SettlementKind.Cash);
        cash.MarkCompleted("{}", DateTimeOffset.UtcNow);
        h.Store.Add(cash);

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    [Fact]
    public async Task MonobankPaymentAlreadyConfirmedByTheProvider_IsNotReminded()
    {
        // The hard acceptance criterion (owner ruling 2026-09-14): MonobankInvoiceReconciliationWorker
        // settles a row late, on its own 15-minute tick, only once it is >70 minutes old — this reminder
        // can fire as early as 60 minutes, before that sweep has necessarily asked. The sweeper must force
        // the SAME live check itself rather than trust the cached Pending read.
        var h = new Harness();
        var (payment, _) = h.SeedMonobankCheckout(hoursUntilClassStarts: 240);
        h.MonobankSaysSettled();

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
        Assert.Equal(PaymentStatus.Completed, h.Store.Single(p => p.Id == payment.Id).Status);
    }

    [Fact]
    public async Task MonobankInvoiceExpiredAtTheProvider_StillGetsTheAbandonedReminder()
    {
        // #5723 — a Monobank invoice is 3600s (60 min) and AbandonedDelay is also 60 min, so the live
        // reconcile this sweep forces (see MonobankPaymentAlreadyConfirmedByTheProvider_IsNotReminded)
        // almost always comes back Expired, not Pending, by the time this fires. Expired IS "abandoned" —
        // nobody paid — and must not be read as "settled, say nothing".
        var h = new Harness();
        var (payment, _) = h.SeedMonobankCheckout(hoursUntilClassStarts: 240);
        h.MonobankSaysExpired();

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(70), CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(PaymentReminderSweeper.AbandonedTemplateKey, only.TemplateKey);
        Assert.Equal(PaymentStatus.Expired, h.Store.Single(p => p.Id == payment.Id).Status);
    }

    [Fact]
    public async Task AlreadyExpiredLocallyBeforeTheSweepEverSeesIt_StillGetsTheAbandonedReminder()
    {
        // #5808 — MonobankPaymentAlreadyConfirmedByTheProvider_IsNotReminded and
        // MonobankInvoiceExpiredAtTheProvider_StillGetsTheAbandonedReminder both cover the live reconcile
        // this sweep forces on a row that is still LOCALLY Pending when the sweep reads it. This covers
        // the case #5723 missed: MonobankInvoiceReconciliationWorker's OWN 15-minute tick can reach the
        // row FIRST (it may fire at 70 minutes, before this sweep's own 70-minute tick does) and commit it
        // Expired straight to the store — no live call inside RemindOneAsync involved at all. A candidate
        // query that still filters on locally-Pending would never even offer this row to RemindOneAsync
        // again, silently dropping every reminder for it, including the one reminder.
        var h = new Harness();
        var (payment, _) = h.SeedMonobankCheckout(hoursUntilClassStarts: 240);
        payment.Expire(payment.CreatedAt.AddMinutes(70));

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddMinutes(75), CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(PaymentReminderSweeper.AbandonedTemplateKey, only.TemplateKey);
    }

    [Fact]
    public async Task LiqPayExpiredByTheTwentyFourHourTtl_StillGetsTheAbandonedReminder()
    {
        // #5808 (code review) — the same failure mode as
        // AlreadyExpiredLocallyBeforeTheSweepEverSeesIt_StillGetsTheAbandonedReminder, but for the OTHER
        // path a row leaves Pending: ExpireStalePaymentsCommand's provider-agnostic 24h Ttl is the ONLY
        // thing that ever reaps a LiqPay row (no status endpoint to reconcile against), so a candidate
        // query that stayed Monobank-only for its Expired half would reproduce #5808 for LiqPay the moment
        // a sweep first sees the row more than 24h after the checkout was abandoned.
        var h = new Harness();
        var (payment, _) = h.SeedLiqPayCheckout(hoursUntilClassStarts: 48);
        payment.Expire(payment.CreatedAt.AddHours(24));

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddHours(25), CancellationToken.None);

        Assert.Equal(1, sent);
        var only = Assert.Single(h.Attempted);
        Assert.Equal(PaymentReminderSweeper.AbandonedTemplateKey, only.TemplateKey);
    }

    [Fact]
    public async Task NonBookingCheckout_IsIgnored()
    {
        var h = new Harness();
        // A membership purchase's subject-ref convention, not a booking's — BookingPaymentOrderId.
        // TryParseBookingId reads this as "not mine", the same way ReleaseSeatOnPaymentAbandonmentHandler
        // does for the identical shape.
        var order = Order.Create(
            Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()),
            "membership-" + Guid.NewGuid(), 50000, "Membership", DateTimeOffset.UtcNow);
        var payment = Payment.Create(
            Tenant, order.Id, order.ClientId, order.CurrentSubjectRef, order.AmountDueKopecks, "Membership",
            provider: PaymentProvider.LiqPay);
        h.Store.Add(payment);
        h.Orders.Add(order);

        var sent = await h.Sweeper.SweepAsync(payment.CreatedAt.AddDays(1), CancellationToken.None);

        Assert.Equal(0, sent);
        Assert.Empty(h.Attempted);
    }

    private sealed class Harness
    {
        public List<Payment> Store { get; } = [];
        public List<Order> Orders { get; } = [];
        public List<(string TemplateKey, string RecipientRef, string CorrelationKey, IReadOnlyDictionary<string, string> Parameters)> Attempted { get; } = [];
        public PaymentReminderSweeper Sweeper { get; }
        public Action<string, string> MarkDelivered { get; private set; } = (_, _) => { };
        public List<NotificationChannel> Channels { get; } = [];
        public List<string> Warnings { get; } = [];
        private readonly PlatformActorId _payerActor = PlatformActorId.New();

        public Guid PayerClientId { get; } = Guid.NewGuid();
        public Guid SlotId { get; private set; }

        private readonly List<Booking> _bookings = [];
        private readonly List<ScheduleSlot> _slots = [];
        private readonly IMonobankApiClient _monobankApi = Substitute.For<IMonobankApiClient>();

        public Harness(bool emailSwitchedOn = true, bool payerHasADevice = false)
        {
            var payments = Substitute.For<IPaymentRepository>();
            payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(Store.FirstOrDefault(
                    p => p.Id == ci.Arg<PaymentId>() && p.TenantId == ci.Arg<TenantId>())));
            payments.GetReminderCandidatesAsync(
                    Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var createdBefore = ci.ArgAt<DateTimeOffset>(0);
                    var expiredNotBefore = ci.ArgAt<DateTimeOffset>(1);
                    var take = ci.ArgAt<int>(2);
                    return (IReadOnlyList<Payment>)Store
                        .Where(p => p.CreatedAt < createdBefore
                            && (p.Status == PaymentStatus.Pending
                                || (p.Status == PaymentStatus.Expired
                                    && p.ExpiredAt is not null && p.ExpiredAt >= expiredNotBefore)))
                        .OrderBy(p => p.CreatedAt).Take(take).ToList();
                });
            payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => (IReadOnlyList<Payment>)Store
                    .Where(p => p.OrderId == ci.Arg<OrderId>() && p.TenantId == ci.Arg<TenantId>()).ToList());
            payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);

            var orders = Substitute.For<IOrderRepository>();
            orders.FindAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(Orders.FirstOrDefault(
                    o => o.Id == ci.Arg<OrderId>() && o.TenantId == ci.Arg<TenantId>())));
            orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(Orders.FirstOrDefault(
                    o => o.TenantId == ci.Arg<TenantId>() && o.CurrentSubjectRef == ci.ArgAt<string>(1))));

            var bookings = Substitute.For<IBookingRepository>();
            bookings.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci => Task.FromResult(_bookings.FirstOrDefault(b => b.Id == ci.Arg<BookingId>())));

            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.GetByIdsAsync(Arg.Any<TenantId>(), Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var ids = ci.Arg<IReadOnlyCollection<ScheduleSlotId>>().Select(i => i.Value).ToHashSet();
                    return (IReadOnlyList<ScheduleSlot>)_slots.Where(s => ids.Contains(s.Id.Value)).ToList();
                });

            var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
            credentials.ResolveAsync(Arg.Any<ConnectionOwner>(), Arg.Any<PaymentProvider>(), Arg.Any<CancellationToken>())
                .Returns(new ResolvedProviderCredential("token", IsPlatformFallback: false));

            // #5887 — this sweep test exercises status reconciliation only, never the replay path, so
            // the queue/encryption/signature/wallet-save dependencies just need to be valid, non-throwing
            // collaborators rather than anything meaningfully seeded.
            var queuedCallbacks = Substitute.For<IQueuedMonobankCallbackRepository>();
            var encryption = Substitute.For<ICredentialEncryptionService>();
            var signature = Substitute.For<IMonobankSignatureService>();
            var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(
                Substitute.For<IStoredPaymentMethodRepository>(), encryption, Substitute.For<IProviderTokenHasher>());

            var reconcile = new ReconcileMonobankInvoicesHandler(
                payments, orders, _monobankApi, credentials, queuedCallbacks, encryption, signature,
                saveStoredPaymentMethod, NullLogger<ReconcileMonobankInvoicesHandler>.Instance);

            // A real (status-aware) store — the actual mechanism the sweep's idempotency rests on, not a
            // stand-in for it. Mirrors NotificationRepository.ExistsForCorrelationAsync exactly: a one-shot
            // reminder template's row is a duplicate at ANY status (#5719); every other template only while
            // still Requested — a terminal Sent/Failed row must not block a resend.
            var store = new List<NotificationRequest>();
            var notifications = Substitute.For<INotificationRepository>();
            notifications.ExistsForCorrelationAsync(
                Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var templateKey = ci.ArgAt<string>(4);
                    var anyStatus = OneShotReminderTemplates.Contains(templateKey);
                    return store.Any(n =>
                        n.TenantId == ci.ArgAt<TenantId>(0) && n.RecipientRef == ci.ArgAt<string>(1)
                        && n.CorrelationKey == ci.ArgAt<string>(2) && n.Channel == ci.ArgAt<NotificationChannel>(3)
                        && n.TemplateKey == templateKey
                        && (anyStatus || n.Status == NotificationDeliveryStatus.Requested));
                });
            notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    var r = ci.Arg<NotificationRequest>();
                    var isDuplicate = store.Any(n =>
                        n.TenantId == r.TenantId && n.RecipientRef == r.RecipientRef
                        && n.CorrelationKey == r.CorrelationKey && n.Channel == r.Channel
                        && n.TemplateKey == r.TemplateKey && n.Status == NotificationDeliveryStatus.Requested);
                    if (isDuplicate)
                        return Task.FromResult(false);
                    store.Add(r);
                    Attempted.Add((r.TemplateKey, r.RecipientRef, r.CorrelationKey, r.Parameters));
                    Channels.Add(r.Channel);
                    return Task.FromResult(true);
                });
            MarkDelivered = (templateKey, correlationKey) =>
                store.First(n => n.TemplateKey == templateKey && n.CorrelationKey == correlationKey)
                    .MarkSent("attempt-1", "msg-1", DateTimeOffset.UtcNow);

            var request = new RequestNotificationHandler(
                notifications,
                emailSwitchedOn ? ExplicitEmailOptIn.Preferences() : Substitute.For<INotificationPreferenceRepository>(),
                emailSwitchedOn ? ExplicitEmailOptIn.PlatformPreferences() : Substitute.For<IPlatformNotificationPreferenceRepository>(),
                Substitute.For<IQuietHoursRepository>(),
                Substitute.For<IDigestPreferenceRepository>(),
                Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

            Sweeper = new PaymentReminderSweeper(
                payments, orders, bookings, new GetSlotsByIdsQueryHandler(slots), reconcile, request,
                new HostPushRequester(request, PushDevices.For(payerHasADevice ? _payerActor : null), TimeProvider.System, NullLogger<HostPushRequester>.Instance), new PayerPushActorResolver(PayerClients()),
                new WarningLog(Warnings));
        }

        private IClientRepository PayerClients()
        {
            var clients = Substitute.For<IClientRepository>();
            clients.FindAsync(Arg.Any<CrmClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ci =>
                {
                    return Task.FromResult<Client?>(Client.CreateLinked(ci.Arg<TenantId>(), _payerActor, null, "Payer"));
                });
            return clients;
        }

        private sealed class WarningLog(List<string> warnings) : ILogger<PaymentReminderSweeper>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= LogLevel.Warning)
                    warnings.Add(formatter(state, exception));
            }
        }

        public void MonobankSaysSettled() =>
            _monobankApi.GetInvoiceStatusAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(new MonobankInvoiceStatusResult("success", FailureCode: null, RawBody: "{}"));

        public void MonobankSaysExpired() =>
            _monobankApi.GetInvoiceStatusAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
                .Returns(new MonobankInvoiceStatusResult("expired", FailureCode: null, RawBody: "{}"));

        public (Payment Payment, DateTimeOffset SlotStart) SeedLiqPayCheckout(double hoursUntilClassStarts) =>
            Seed(PaymentProvider.LiqPay, hoursUntilClassStarts);

        public (Payment Payment, DateTimeOffset SlotStart) SeedMonobankCheckout(double hoursUntilClassStarts) =>
            Seed(PaymentProvider.Monobank, hoursUntilClassStarts);

        private (Payment, DateTimeOffset) Seed(PaymentProvider provider, double hoursUntilClassStarts)
        {
            var slotStart = DateTimeOffset.UtcNow.AddHours(hoursUntilClassStarts);
            var slot = ScheduleSlot.Create(
                Tenant, "Class", new TimeRange(slotStart, slotStart.AddHours(1)), 10, "yoga", HallId.New(),
                priceKopecks: 30000);
            _slots.Add(slot);
            SlotId = slot.Id.Value;

            var booking = Booking.Create(
                Tenant, new BookingClientId(PayerClientId), new BookingSlotId(slot.Id.Value),
                tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: slotStart, nowUtc: DateTimeOffset.UtcNow);
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
            _bookings.Add(booking);

            // Booking.Create mints its own id — the subject ref must be derived FROM it, not from a
            // separately generated guid, or BookingPaymentOrderId.TryParseBookingId resolves a booking
            // this sweep can never find.
            var bookingId = booking.Id.Value;
            var subjectRef = BookingPaymentOrderId.For(bookingId);
            var order = Order.Create(
                Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(PayerClientId), subjectRef,
                30000, "Class booking", DateTimeOffset.UtcNow);
            Orders.Add(order);

            var payment = Payment.Create(
                Tenant, order.Id, order.ClientId, subjectRef, 30000, "Class booking", provider: provider);
            if (provider == PaymentProvider.Monobank)
                payment.AttachMonobankInvoice(new MonobankInvoiceId(Guid.NewGuid().ToString()), "https://pay.example/x", DateTimeOffset.UtcNow);
            Store.Add(payment);

            return (payment, slotStart);
        }
    }
}
