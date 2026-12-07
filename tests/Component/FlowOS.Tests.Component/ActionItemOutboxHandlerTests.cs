using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics.Metrics;
using NSubstitute;
using Xunit;
using AttendanceSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Tests.Component;

// #7349 — the events that create and close «Потребує дії», through the real handlers and the real repository, fed the payload
// exactly as the outbox stores it (the event serialised by System.Text.Json), so a field the serialiser cannot round-trip
// shows here and not in production.
public sealed class ActionItemOutboxHandlerTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _db = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);

    public void Dispose() => _db.Dispose();

    private ActionItemRepository Repo() => new(_db);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(
            OutboxMessage.For(Studio, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now),
            CancellationToken.None);

    private CreateActionItemHandler Create() => new(Repo());

    private ResolveActionItemsHandler Resolve() => new(Repo());

    // What the money handlers read to learn whose an order is (#11704). Nothing seeded: not found, which leaves the row the studio's.
    private readonly IPaymentRepository _moneyPayments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _moneyOrders = Substitute.For<IOrderRepository>();

    private PaymentRefundOwedActionItemHandler RefundOwedItems() => new(Create(), _time, _moneyPayments, _moneyOrders);

    private PaymentMonobankSettledAfterFailureActionItemHandler MonobankLateItems() => new(Create(), _time, _moneyPayments, _moneyOrders);

    private PaymentLiqPaySettledAfterFailureActionItemHandler LiqPayLateItems() => new(Create(), _time, _moneyPayments, _moneyOrders);

    private PaymentMovedToOrderOnMergeActionItemHandler MergeItems() => new(Create(), _time, _moneyOrders);

    private (Order Order, Payment Payment) Money(ConnectionOwner payee)
    {
        var order = Order.Create(Studio, payee, PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", Now);
        var payment = Payment.Create(Studio, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, "Yoga class");
        payment.MarkCompleted("callback", Now);
        payment.MarkRefundOwed(RefundOwedReason.BookingCancelled, Now);
        _moneyOrders.FindAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
        _moneyPayments.FindAsync(payment.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(payment));
        return (order, payment);
    }

    // #11704 (INV-PAY-040) — the row of money is its payee's, whichever way it became a matter: a practitioner's (a renter's class in the studio's hall) is their own and the space has none; the studio's is the space's.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMoneyRow_IsThePayees_OnEveryWayItIsRaised(bool practitionerPayee)
    {
        var practitioner = PlatformActorId.New();
        ConnectionOwner Payee() => practitionerPayee ? ConnectionOwner.Practitioner(practitioner) : ConnectionOwner.Studio(Studio);
        var owed = Money(Payee());
        var monobank = Money(Payee());
        var liqPay = Money(Payee());
        var merged = Money(Payee());

        await SendAsync(RefundOwedItems(), new PaymentRefundOwed(Studio, owed.Payment.Id, "booking-1", "booking.cancelled", Now));
        await SendAsync(MonobankLateItems(), new MonobankPaymentSettledAfterFailure(Studio, monobank.Payment.Id, "booking-1", new MonobankInvoiceId("inv-1"), "monobank.provider_failed", Now));
        await SendAsync(LiqPayLateItems(), new LiqPayPaymentSettledAfterFailure(Studio, liqPay.Payment.Id, "booking-1", "payment.provider_failed", Now));
        await SendAsync(MergeItems(), new PaymentMovedToOrderOnMerge(Studio, PaymentId.New(), OrderId.New(), merged.Order.Id, Now));

        var recipient = practitionerPayee ? RecipientRef.ForActor(practitioner.Value).ToString() : ActionItemRecipient.ForSpace(Studio).Value;
        var rows = await AllAsync();
        Assert.Equal(4, rows.Count);
        Assert.All(rows, row => Assert.Equal((recipient, (TenantId?)Studio), (row.RecipientRef, row.TenantId)));
    }

    private sealed class SweepEnd : ILogger<RefundOwedActionItemBackfillWorker>
    {
        private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Ended => _ended.Task;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (formatter(state, exception).Contains("this sweep", StringComparison.Ordinal))
                _ended.TrySetResult();
        }
    }

    // The hourly sweep that opens a missing «refund owed» row opens each payee's own.
    [Fact]
    public async Task TheRefundOwedSweep_OpensEachPayeesOwnRow()
    {
        var teacher = PlatformActorId.New();
        var studios = Money(ConnectionOwner.Studio(Studio));
        var practitioners = Money(ConnectionOwner.Practitioner(teacher));
        _moneyPayments.GetRefundOwedAsync(Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([practitioners.Payment, studios.Payment]));
        var registration = new WorkerHeartbeatRegistration(
            typeof(RefundOwedActionItemBackfillWorker), "refund-owed-action-item-backfill", RefundOwedActionItemBackfillWorker.SweepInterval,
            WorkerHeartbeatServiceCollectionExtensions.StalenessThresholdFor(RefundOwedActionItemBackfillWorker.SweepInterval, WorkerHeartbeatServiceCollectionExtensions.DefaultStalenessFactor));
        await using var meters = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var heartbeat = new WorkerHeartbeatContext(new WorkerHeartbeatRegistry(_time, meters.GetRequiredService<IMeterFactory>()), [registration]);
        await using var services = new ServiceCollection()
            .AddSingleton(_moneyPayments)
            .AddSingleton(_moneyOrders)
            .AddScoped(_ => Create())
            .BuildServiceProvider();
        var log = new SweepEnd();
        using var worker = new RefundOwedActionItemBackfillWorker(heartbeat, services.GetRequiredService<IServiceScopeFactory>(), _time, log);

        // The first tick runs at start; its last line says it is over.
        await worker.StartAsync(CancellationToken.None);
        await log.Ended.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);

        var rows = (await AllAsync()).ToDictionary(r => r.SubjectId, r => r.RecipientRef);
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, rows[studios.Payment.Id.Value]);
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), rows[practitioners.Payment.Id.Value]);
        Assert.Equal(2, rows.Count);
    }

    private Task<List<ActionItem>> AllAsync() => _db.ActionItems.AsNoTracking().ToListAsync();

    private static TrustSubjectRef Actor(PlatformActorId actor) => TrustSubjectRef.From(actor);

    private static ActOccurrenceOpened Opened(ActOccurrenceId id, TrustSubjectRef? conductor, DateTimeOffset? end = null) =>
        new(id, AttendanceSlotId.New(), Studio, end ?? Now.AddHours(1), Now, conductor);

    [Fact]
    public async Task AnOpenedClassWithAPlatformConductor_GivesThatPersonAnItem_VisibleWhenTheClassEnds()
    {
        var occurrence = ActOccurrenceId.New();
        var teacher = PlatformActorId.New();

        await SendAsync(new ActOccurrenceOpenedActionItemHandler(Create(), _time), Opened(occurrence, Actor(teacher), end: Now.AddHours(2)));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.MarkAttendance, item.Type);
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), item.RecipientRef);
        Assert.Equal(occurrence.Value, item.SubjectId);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(Now.AddHours(2), item.VisibleFromUtc);
        Assert.False(item.IsVisibleAt(Now.AddHours(1)));
        Assert.True(item.IsVisibleAt(Now.AddHours(2)));
    }

    [Fact]
    public async Task AnOpenedClassWithNoConductor_GivesTheSpaceTheItem_TheHostConducts()
    {
        await SendAsync(new ActOccurrenceOpenedActionItemHandler(Create(), _time), Opened(ActOccurrenceId.New(), null));

        Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, Assert.Single(await AllAsync()).RecipientRef);
    }

    [Fact]
    public async Task AConductorWhoIsOnlyAStudioSurrogate_HasNoPersonToAddress_SoTheSpaceGetsTheItem()
    {
        var surrogate = TrustSubjectRef.From(Studio, new FlowOS.Modules.Attendance.Domain.ValueObjects.ClientId(Guid.NewGuid()));

        await SendAsync(new ActOccurrenceOpenedActionItemHandler(Create(), _time), Opened(ActOccurrenceId.New(), surrogate));

        Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, Assert.Single(await AllAsync()).RecipientRef);
    }

    // DEC-364 — a class with no studio has no tenant. The item is the conductor's own, with no tenant (ActionItem is INullableTenantOwned, DEC-361)…
    [Fact]
    public async Task AnOpenedClassWithNoStudioAndAPlatformConductor_GivesThatPersonAnItemWithNoTenant()
    {
        var teacher = PlatformActorId.New();
        var opened = new ActOccurrenceOpened(ActOccurrenceId.New(), AttendanceSlotId.New(), null, Now.AddHours(1), Now, Actor(teacher));

        await SendAsync(new ActOccurrenceOpenedActionItemHandler(Create(), _time), opened);

        var item = Assert.Single(await AllAsync());
        Assert.Null(item.TenantId);
        Assert.Equal(RecipientRef.ForActor(teacher.Value).ToString(), item.RecipientRef);
    }

    // …and with no studio and nobody named there is nobody to address: a space needs a tenant. It must not throw and must not invent a recipient.
    [Fact]
    public async Task AnOpenedClassWithNoStudioAndNoConductor_GivesNobodyAnItem_AndDoesNotThrow()
    {
        var opened = new ActOccurrenceOpened(ActOccurrenceId.New(), AttendanceSlotId.New(), null, Now.AddHours(1), Now);

        await SendAsync(new ActOccurrenceOpenedActionItemHandler(Create(), _time), opened);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task SealingOrAbandoningAClassWithNoStudio_ClosesItsItem()
    {
        var sealedId = ActOccurrenceId.New();
        var abandonedId = ActOccurrenceId.New();
        var teacher = Actor(PlatformActorId.New());
        var opened = new ActOccurrenceOpenedActionItemHandler(Create(), _time);
        await SendAsync(opened, new ActOccurrenceOpened(sealedId, AttendanceSlotId.New(), null, Now.AddHours(1), Now, teacher));
        await SendAsync(opened, new ActOccurrenceOpened(abandonedId, AttendanceSlotId.New(), null, Now.AddHours(1), Now, teacher));

        await SendAsync(new OccurrenceSealedActionItemHandler(Resolve(), _time), new OccurrenceSealed(sealedId, AttendanceSlotId.New(), null, true, Now));
        await SendAsync(new OccurrenceAbandonedActionItemHandler(Resolve(), _time), new OccurrenceAbandoned(abandonedId, AttendanceSlotId.New(), null, "slot_cancelled", Now));

        Assert.All(await AllAsync(), item => Assert.Equal(ActionItemStatus.Done, item.Status));
    }

    [Fact]
    public async Task TheOpenedEventDeliveredTwice_GivesOneItem()
    {
        var opened = Opened(ActOccurrenceId.New(), Actor(PlatformActorId.New()));
        var handler = new ActOccurrenceOpenedActionItemHandler(Create(), _time);

        await SendAsync(handler, opened);
        await SendAsync(handler, opened);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task SealingTheClass_ClosesTheItem_AndAbandoningItDoesToo()
    {
        var sealedId = ActOccurrenceId.New();
        var abandonedId = ActOccurrenceId.New();
        var opened = new ActOccurrenceOpenedActionItemHandler(Create(), _time);
        await SendAsync(opened, Opened(sealedId, null));
        await SendAsync(opened, Opened(abandonedId, null));

        await SendAsync(new OccurrenceSealedActionItemHandler(Resolve(), _time), new OccurrenceSealed(sealedId, AttendanceSlotId.New(), Studio, true, Now));
        await SendAsync(new OccurrenceAbandonedActionItemHandler(Resolve(), _time), new OccurrenceAbandoned(abandonedId, AttendanceSlotId.New(), Studio, "slot_cancelled", Now));

        Assert.All(await AllAsync(), item => Assert.Equal(ActionItemStatus.Done, item.Status));
    }

    [Fact]
    public async Task AStudentMarkedPresentEarly_ClosesTheItemBeforeItAppears_AndATeacherBeingPresentDoesNot()
    {
        var occurrence = ActOccurrenceId.New();
        await SendAsync(new ActOccurrenceOpenedActionItemHandler(Create(), _time), Opened(occurrence, null, end: Now.AddHours(1)));
        var handler = new ParticipantMarkedPresentActionItemHandler(Resolve(), _time);

        await SendAsync(handler, new ParticipantMarkedPresent(occurrence, ActRole.Teacher, Actor(PlatformActorId.New()), CommitKind.Booked, Now));
        Assert.True(Assert.Single(await AllAsync()).IsOpen);

        await SendAsync(handler, new ParticipantMarkedPresent(occurrence, ActRole.Student, Actor(PlatformActorId.New()), CommitKind.Booked, Now));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
        Assert.False(item.IsVisibleAt(Now.AddHours(2)));
    }

    [Fact]
    public async Task ARedeliveredOpenedEvent_AfterTheClassWasSealed_DoesNotReopenTheItem()
    {
        var occurrence = ActOccurrenceId.New();
        var opened = Opened(occurrence, null);
        var handler = new ActOccurrenceOpenedActionItemHandler(Create(), _time);
        await SendAsync(handler, opened);
        await SendAsync(new OccurrenceSealedActionItemHandler(Resolve(), _time), new OccurrenceSealed(occurrence, AttendanceSlotId.New(), Studio, true, Now));

        await SendAsync(handler, opened);

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ARefundOwed_IsAnItemForTheSpace_AndEachWayOfRefundingTheChargeClosesIt()
    {
        var charges = new[] { PaymentId.New(), PaymentId.New(), PaymentId.New() };
        var owed = RefundOwedItems();
        foreach (var charge in charges)
            await SendAsync(owed, new PaymentRefundOwed(Studio, charge, "order-1", "booking.cancelled", Now));

        var all = await AllAsync();
        Assert.Equal(3, all.Count);
        Assert.All(all, item => Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, item.RecipientRef));

        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), new PaymentRefunded(Studio, charges[0], "order-1", "booking.cancelled", Now));
        await SendAsync(new PaymentRefundedManuallyActionItemHandler(Resolve(), _time), new PaymentRefundedManually(Studio, charges[1], "order-1", "booking.cancelled", "actor", "ref-1", Now));
        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), new PaymentRefunded(Studio, charges[2], "order-1", "booking.cancelled", Now));

        Assert.All(await AllAsync(), item => Assert.Equal(ActionItemStatus.Done, item.Status));
    }

    // #12331 — delivery is at-least-once: a return of the first obligation that arrives again must not close the item of the second.
    [Fact]
    public async Task ARedeliveredReturnOfAnEarlierObligation_LeavesTheLaterOneOpen_AndItsOwnReturnClosesIt()
    {
        var charge = PaymentId.New();
        var firstReturn = new PaymentRefunded(Studio, charge, "order-1", "booking.cancelled", Now.AddMinutes(5));
        await SendAsync(RefundOwedItems(), new PaymentRefundOwed(Studio, charge, "order-1", "booking.cancelled", Now));
        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), firstReturn);
        await SendAsync(RefundOwedItems(), new PaymentRefundOwed(Studio, charge, "order-1", "booking.cancelled", Now.AddDays(1)));

        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), firstReturn);
        await SendAsync(new PaymentRefundedManuallyActionItemHandler(Resolve(), _time), new PaymentRefundedManually(Studio, charge, "order-1", "booking.cancelled", "actor", "ref-1", Now.AddMinutes(5)));
        await SendAsync(new LateSettlementCreditedActionItemHandler(Resolve(), _time), new LateSettlementCredited(Studio, charge, "order-1", Now.AddMinutes(5)));

        Assert.True(Assert.Single(await AllAsync()).IsOpen);

        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), new PaymentRefunded(Studio, charge, "order-1", "booking.cancelled", Now.AddDays(2)));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #10901 — a late success on either rail lands the row in RefundOwed and raises only its own event, never PaymentRefundOwed.
    [Fact]
    public async Task ALateSettlementAfterFailure_OnEitherRail_IsARefundOwedItemForTheSpace_ClosedByTheRefund()
    {
        var monobank = PaymentId.New();
        var liqPay = PaymentId.New();

        await SendAsync(
            MonobankLateItems(),
            new MonobankPaymentSettledAfterFailure(Studio, monobank, "order-1", new MonobankInvoiceId("inv-1"), "monobank.provider_failed", Now));
        await SendAsync(
            LiqPayLateItems(),
            new LiqPayPaymentSettledAfterFailure(Studio, liqPay, "order-2", "payment.provider_failed", Now));

        var all = await AllAsync();
        Assert.Equal(2, all.Count);
        Assert.All(all, item =>
        {
            Assert.Equal(ActionItemType.RefundOwed, item.Type);
            Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, item.RecipientRef);
            Assert.True(item.IsOpen);
        });

        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), new PaymentRefunded(Studio, monobank, "order-1", "booking.cancelled", Now));
        await SendAsync(new PaymentRefundedActionItemHandler(Resolve(), _time), new PaymentRefunded(Studio, liqPay, "order-2", "booking.cancelled", Now));

        Assert.All(await AllAsync(), item => Assert.Equal(ActionItemStatus.Done, item.Status));
    }

    // D52-X17 (#11261) — «Зарахувати»: the host kept the late payment, so the «Потрібно повернути» item it opened is done, not left standing.
    [Fact]
    public async Task AKeptLateSettlement_ClosesTheRefundOwedItem()
    {
        var payment = PaymentId.New();
        await SendAsync(
            MonobankLateItems(),
            new MonobankPaymentSettledAfterFailure(Studio, payment, "order-3", new MonobankInvoiceId("inv-3"), "monobank.provider_failed", Now));
        Assert.True(Assert.Single(await AllAsync()).IsOpen);

        await SendAsync(new LateSettlementCreditedActionItemHandler(Resolve(), _time), new LateSettlementCredited(Studio, payment, "order-3", Now));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #10901 — the late-settlement event, its replay and the PaymentRefundOwed of the same payment all name one subject: one item, never two.
    [Fact]
    public async Task TheSamePaymentOwedByTwoEventsAndAReplay_IsOneItem()
    {
        var payment = PaymentId.New();
        var late = new MonobankPaymentSettledAfterFailure(Studio, payment, "order-1", new MonobankInvoiceId("inv-1"), "monobank.provider_failed", Now);
        var handler = MonobankLateItems();

        await SendAsync(handler, late);
        await SendAsync(handler, late);
        await SendAsync(RefundOwedItems(), new PaymentRefundOwed(Studio, payment, "order-1", "payment.late_settlement_after_failure", Now));

        Assert.Single(await AllAsync());
    }

    // #10937 H6 (board ActualHostOverpaid) — an over-settled order's item closes when the LEDGER of the order reads zero again, not because a refund happened: a refund of only part of the
    // excess leaves it open, the refund that brings the balance back closes it.
    [Fact]
    public async Task AnOverSettledOrdersItem_ClosesOnlyWhenTheRecordedRefundsBringTheBalanceBackToZero()
    {
        var order = Order.Create(Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", Now);
        Payment Cash()
        {
            var payment = Payment.Create(Studio, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, "Yoga class", SettlementKind.Cash);
            payment.Accept("cash", Now);
            return payment;
        }

        var first = Cash();
        var second = Cash();
        var partial = Payment.CreateRecordedRefund(Studio, order.Id, second, 20000, "ref-1", "returned_by_host", "actor", Now);
        var rest = Payment.CreateRecordedRefund(Studio, order.Id, second, 30000, "ref-2", "returned_by_host", "actor", Now);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(partial.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(partial));
        payments.FindAsync(rest.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(rest));
        var handler = new PaymentRefundConfirmedOverSettledActionItemHandler(payments, orders, Resolve(), _time);

        await Create().HandleAsync(
            new CreateActionItemCommand(Studio, ActionItemRecipient.ForSpace(Studio), ActionItemType.OverSettled, ActionItemSubjectKind.Order, order.Id.Value, Now, null, null, Now),
            CancellationToken.None);

        payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns([first, second, partial]);
        await SendAsync(handler, new PaymentRefundConfirmed(Studio, partial.Id, "ref-1", second.Id, Now));
        Assert.True(Assert.Single(await AllAsync()).IsOpen);

        payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns([first, second, partial, rest]);
        await SendAsync(handler, new PaymentRefundConfirmed(Studio, rest.Id, "ref-2", second.Id, Now));
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #7486 layer 8c — a payment moved onto another order by a client merge opens ONE item for the space, on the order that now holds the money twice; a second payment moved onto it
    // or a redelivered message changes nothing.
    [Fact]
    public async Task APaymentMovedOntoAnOrderByAMerge_OpensOneItemForTheSpace_OnThatOrder()
    {
        var kept = OrderId.New();
        var handler = MergeItems();

        await SendAsync(handler, new PaymentMovedToOrderOnMerge(Studio, PaymentId.New(), OrderId.New(), kept, Now));
        await SendAsync(handler, new PaymentMovedToOrderOnMerge(Studio, PaymentId.New(), OrderId.New(), kept, Now));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.MergeDoublePaid, item.Type);
        Assert.Equal(ActionItemSubjectKind.Order, item.SubjectKind);
        Assert.Equal(kept.Value, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).Value, item.RecipientRef);
        Assert.Equal(Studio, item.TenantId);
        Assert.True(item.IsOpen);
    }

    [Fact]
    public async Task AMergeDoublePaidItem_ClosesWhenTheRecordedRefundBringsTheBalanceBackToZero()
    {
        var order = Order.Create(Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 50000, "Yoga class", Now);
        Payment Cash()
        {
            var payment = Payment.Create(Studio, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), Guid.NewGuid().ToString(), 50000, "Yoga class", SettlementKind.Cash);
            payment.Accept("cash", Now);
            return payment;
        }

        var first = Cash();
        var second = Cash();
        var refund = Payment.CreateRecordedRefund(Studio, order.Id, second, 50000, "ref-1", "returned_by_host", "actor", Now);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(refund.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Payment?>(refund));
        payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns([first, second, refund]);

        await SendAsync(MergeItems(), new PaymentMovedToOrderOnMerge(Studio, second.Id, OrderId.New(), order.Id, Now));
        Assert.True(Assert.Single(await AllAsync()).IsOpen);

        await SendAsync(new PaymentRefundConfirmedOverSettledActionItemHandler(payments, orders, Resolve(), _time), new PaymentRefundConfirmed(Studio, refund.Id, "ref-1", second.Id, Now));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    private static WaitlistPromoted Promoted(BookingClientId client, BookingSlotId slot, DateTimeOffset until) =>
        new(Studio, WaitlistEntryId.New(), client, slot, Now, until);

    [Fact]
    public async Task APromotedWaitlistClient_GetsATakeSeatItem_WithTheOffersDeadline()
    {
        var client = new BookingClientId(Guid.NewGuid());
        var slot = BookingSlotId.New();

        await SendAsync(new WaitlistPromotedActionItemHandler(Create(), _time), Promoted(client, slot, Now.AddHours(2)));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.TakeSeat, item.Type);
        Assert.Equal(RecipientRef.ForClient(client.Value).ToString(), item.RecipientRef);
        Assert.Equal(slot.Value, item.SubjectId);
        Assert.Equal(Now.AddHours(2), item.DeadlineUtc);
    }

    // DEC-282 (#8781) — a seat offered to a practitioner's student (an actor under the hall's tenant) is addressed to the ACTOR: the event's ClientId
    // is the wire name of their id and SubjectKind says whose it is. Addressed to a client it would reach nobody.
    [Fact]
    public async Task APromotedActor_GetsTheirTakeSeatItem_AddressedToTheActor_AndTheAnswerClosesOnlyTheirs()
    {
        var actor = Guid.NewGuid();
        var other = Guid.NewGuid();
        var slot = BookingSlotId.New();
        var promoted = new WaitlistPromotedActionItemHandler(Create(), _time);
        await SendAsync(promoted, new WaitlistPromoted(Studio, WaitlistEntryId.New(), new BookingClientId(actor), slot, Now, Now.AddHours(2), BookingSubjectKind.PlatformActor));
        await SendAsync(promoted, new WaitlistPromoted(Studio, WaitlistEntryId.New(), new BookingClientId(other), slot, Now, Now.AddHours(2), BookingSubjectKind.PlatformActor));

        Assert.All(await AllAsync(), item => Assert.True(RecipientRef.TryParse(item.RecipientRef, out var r) && r.IsActor));

        await SendAsync(
            new WaitlistPromotionAcceptedActionItemHandler(Resolve(), _time),
            new WaitlistPromotionAccepted(Studio, WaitlistEntryId.New(), new BookingClientId(actor), slot, Now, BookingSubjectKind.PlatformActor));

        var all = await AllAsync();
        Assert.Equal(ActionItemStatus.Done, all.Single(i => i.RecipientRef == RecipientRef.ForActor(actor).ToString()).Status);
        Assert.True(all.Single(i => i.RecipientRef == RecipientRef.ForActor(other).ToString()).IsOpen);
    }

    [Fact]
    public async Task AnActorsLapsedOffer_ExpiresTheirItem_AndADeclineClosesIt()
    {
        var lapsed = Guid.NewGuid();
        var declined = Guid.NewGuid();
        var slot = BookingSlotId.New();
        var promoted = new WaitlistPromotedActionItemHandler(Create(), _time);
        foreach (var actor in new[] { lapsed, declined })
            await SendAsync(promoted, new WaitlistPromoted(Studio, WaitlistEntryId.New(), new BookingClientId(actor), slot, Now, Now.AddHours(2), BookingSubjectKind.PlatformActor));

        await SendAsync(
            new WaitlistPromotionExpiredActionItemHandler(Resolve(), _time),
            new WaitlistPromotionExpired(Studio, WaitlistEntryId.New(), new BookingClientId(lapsed), slot, BookingBookingId.New(), Now, BookingSubjectKind.PlatformActor));
        await SendAsync(
            new WaitlistPromotionDeclinedActionItemHandler(Resolve(), _time),
            new WaitlistPromotionDeclined(Studio, WaitlistEntryId.New(), new BookingClientId(declined), slot, BookingBookingId.New(), Now, BookingSubjectKind.PlatformActor));

        var all = await AllAsync();
        Assert.Equal(ActionItemStatus.Expired, all.Single(i => i.RecipientRef == RecipientRef.ForActor(lapsed).ToString()).Status);
        Assert.Equal(ActionItemStatus.Done, all.Single(i => i.RecipientRef == RecipientRef.ForActor(declined).ToString()).Status);
    }

    [Fact]
    public async Task TheSameSlotOfferedToTwoClients_IsTwoItems_AndOneExpiringClosesOnlyTheirs_AsExpired()
    {
        var first = new BookingClientId(Guid.NewGuid());
        var second = new BookingClientId(Guid.NewGuid());
        var slot = BookingSlotId.New();
        var promoted = new WaitlistPromotedActionItemHandler(Create(), _time);
        await SendAsync(promoted, Promoted(first, slot, Now.AddHours(2)));
        await SendAsync(promoted, Promoted(second, slot, Now.AddHours(2)));

        await SendAsync(
            new WaitlistPromotionExpiredActionItemHandler(Resolve(), _time),
            new WaitlistPromotionExpired(Studio, WaitlistEntryId.New(), first, slot, BookingBookingId.New(), Now));

        var all = await AllAsync();
        Assert.Equal(2, all.Count);
        Assert.Equal(ActionItemStatus.Expired, all.Single(i => i.RecipientRef == RecipientRef.ForClient(first.Value).ToString()).Status);
        Assert.True(all.Single(i => i.RecipientRef == RecipientRef.ForClient(second.Value).ToString()).IsOpen);
    }

    [Fact]
    public async Task ABookingConfirmedForThatClientAndSlot_ClosesTheirTakeSeatItem_AsDone_AndNobodyElses()
    {
        var client = new BookingClientId(Guid.NewGuid());
        var other = new BookingClientId(Guid.NewGuid());
        var slot = BookingSlotId.New();
        var promoted = new WaitlistPromotedActionItemHandler(Create(), _time);
        await SendAsync(promoted, Promoted(client, slot, Now.AddHours(2)));
        await SendAsync(promoted, Promoted(other, slot, Now.AddHours(2)));

        await SendAsync(
            new BookingConfirmedActionItemHandler(Resolve(), _time),
            new BookingConfirmed(Studio, BookingBookingId.New(), BookingSubject.OfClient(client), slot, null, false, Now));

        var all = await AllAsync();
        Assert.Equal(ActionItemStatus.Done, all.Single(i => i.RecipientRef == RecipientRef.ForClient(client.Value).ToString()).Status);
        Assert.True(all.Single(i => i.RecipientRef == RecipientRef.ForClient(other.Value).ToString()).IsOpen);
    }

    [Fact]
    public async Task AnAnsweredOffer_ClosesOnlyThatClientsItem_AsDone_WhetherTheAnswerWasYesOrNo()
    {
        var yes = new BookingClientId(Guid.NewGuid());
        var no = new BookingClientId(Guid.NewGuid());
        var waiting = new BookingClientId(Guid.NewGuid());
        var slot = BookingSlotId.New();
        var promoted = new WaitlistPromotedActionItemHandler(Create(), _time);
        foreach (var client in new[] { yes, no, waiting })
            await SendAsync(promoted, Promoted(client, slot, Now.AddHours(2)));

        await SendAsync(
            new WaitlistPromotionAcceptedActionItemHandler(Resolve(), _time),
            new WaitlistPromotionAccepted(Studio, WaitlistEntryId.New(), yes, slot, Now));
        await SendAsync(
            new WaitlistPromotionDeclinedActionItemHandler(Resolve(), _time),
            new WaitlistPromotionDeclined(Studio, WaitlistEntryId.New(), no, slot, BookingBookingId.New(), Now));

        var all = await AllAsync();
        Assert.Equal(ActionItemStatus.Done, all.Single(i => i.RecipientRef == RecipientRef.ForClient(yes.Value).ToString()).Status);
        Assert.Equal(ActionItemStatus.Done, all.Single(i => i.RecipientRef == RecipientRef.ForClient(no.Value).ToString()).Status);
        Assert.True(all.Single(i => i.RecipientRef == RecipientRef.ForClient(waiting.Value).ToString()).IsOpen);
    }

    [Fact]
    public async Task TheAcceptanceAndTheBookingBothArriving_CloseTheItemOnce_WhicheverComesFirst()
    {
        var client = new BookingClientId(Guid.NewGuid());
        var slot = BookingSlotId.New();
        await SendAsync(new WaitlistPromotedActionItemHandler(Create(), _time), Promoted(client, slot, Now.AddHours(2)));

        await SendAsync(
            new BookingConfirmedActionItemHandler(Resolve(), _time),
            new BookingConfirmed(Studio, BookingBookingId.New(), BookingSubject.OfClient(client), slot, null, false, Now));
        await SendAsync(
            new WaitlistPromotionAcceptedActionItemHandler(Resolve(), _time),
            new WaitlistPromotionAccepted(Studio, WaitlistEntryId.New(), client, slot, Now.AddSeconds(1)));

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemStatus.Done, item.Status);
        Assert.Equal(Now, item.ClosedAtUtc);
    }

    [Fact]
    public async Task ABookingConfirmedForAPlatformActor_HasNoClientItemToClose()
    {
        var client = new BookingClientId(Guid.NewGuid());
        var slot = BookingSlotId.New();
        await SendAsync(new WaitlistPromotedActionItemHandler(Create(), _time), Promoted(client, slot, Now.AddHours(2)));

        await SendAsync(
            new BookingConfirmedActionItemHandler(Resolve(), _time),
            new BookingConfirmed(null, BookingBookingId.New(), BookingSubject.OfActor(PlatformActorId.New()), slot, null, false, Now));

        Assert.True(Assert.Single(await AllAsync()).IsOpen);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
