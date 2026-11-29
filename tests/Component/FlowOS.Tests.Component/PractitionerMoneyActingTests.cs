// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications.ActionItems;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11704 (INV-PAY-040) — the sheets of a practitioner's money rows act as the payee: only the signed-in practitioner the order names does; anyone else acts as the studio, which the domain refuses on that order.
public sealed class PractitionerMoneyActingTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassEnd = Now.AddHours(-1);

    private sealed class SignedIn(PlatformActorId actor) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, actor.Value.ToString())], "test"))));
    }

    private static IServiceProvider Circuit(PlatformActorId actor) =>
        new ServiceCollection().AddSingleton<AuthenticationStateProvider>(new SignedIn(actor)).BuildServiceProvider();

    private sealed class Money
    {
        public PlatformActorId Teacher { get; } = PlatformActorId.New();
        public Order Order { get; }
        public Payment Payment { get; }
        public IPaymentRepository Payments { get; } = Substitute.For<IPaymentRepository>();
        public IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();
        public IPaymentProviderConnectionRepository Connections { get; } = Substitute.For<IPaymentProviderConnectionRepository>();
        public IServiceScopeFactory Scopes { get; }

        // twice: the order holds two settlements, so it is over-settled; otherwise one payment taken in cash and owed back.
        public Money(bool twice = false, bool studiosOwn = false, bool onTerminal = false, bool unpaid = false, Func<Money, IOrderRepository>? perScopeOrders = null)
        {
            Order = Order.Create(Studio, studiosOwn ? ConnectionOwner.Studio(Studio) : ConnectionOwner.Practitioner(Teacher), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 50000, "Йога", Now);
            Payment = onTerminal ? Terminal() : Cash();
            List<Payment> ledger = [Payment];
            if (unpaid)
                ledger = [];
            else if (twice)
                ledger.Add(Cash());
            else
                Payment.MarkRefundOwed("booking.cancelled", Now);

            Connections.FindAsync(Order.Payee, PaymentProvider.MonobankTerminal, Arg.Any<CancellationToken>()).Returns(
                PaymentProviderConnection.Connect(Order.Payee, PaymentProvider.MonobankTerminal, new ProviderCredential("cipher"), null, Guid.NewGuid(), Now));
            var credentials = Substitute.For<IPaymentProviderCredentialResolver>();
            credentials.ResolveAsync(Order.Payee, PaymentProvider.MonobankTerminal, Arg.Any<CancellationToken>())
                .Returns(new ResolvedProviderCredential(MonobankTerminalCredential.Create("teacherToken", "MT999999").Encode(), IsPlatformFallback: false));
            var deeplinks = Substitute.For<IMonobankTerminalDeeplinkBuilder>();
            deeplinks.IsConfigured.Returns(true);

            Payments.FindAsync(Payment.Id, Studio, Arg.Any<CancellationToken>()).Returns(Payment);
            Payments.GetByOrderAsync(Order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>(ledger));
            Payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
            Payments.TrySaveConcurrentlyAsync(Arg.Any<IReadOnlyCollection<Payment>>(), Arg.Any<CancellationToken>()).Returns(true);
            Orders.FindAsync(Order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Order);
            Orders.GetByPayeeAsync(Order.Payee, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Order>>([Order]));

            var services = new ServiceCollection();
            services.AddSingleton(Payments);
            services.AddSingleton(Orders);
            services.AddSingleton(Substitute.For<ITenantPaymentPolicyRepository>());
            services.AddSingleton<IRefundProviderRegistry>(new RefundProviderRegistry([]));
            services.AddSingleton(TimeProvider.System);
            services.AddScoped<SettleRefundHandler>();
            services.AddScoped<RefundByChosenWayHandler>();
            services.AddScoped<RecordRefundHandler>();
            services.AddScoped<GetOverSettledOrdersByPayeeQueryHandler>();
            // The class the order is for, as the credit's sheet reads it: one booking, one slot that ends at ClassEnd.
            var slot = ScheduleSlot.CreateHistoricalFixture(Studio, "Йога", new TimeRange(ClassEnd.AddHours(-1), ClassEnd), 8, "Hatha", null, ownedBy: SlotOwner.Practitioner(Teacher));
            var bookingSlots = Substitute.For<IBookingSlotLookup>();
            bookingSlots.GetSlotIdsAsync(Arg.Any<IReadOnlyCollection<BookingId>>(), Arg.Any<CancellationToken>())
                .Returns(call => Task.FromResult<IReadOnlyDictionary<BookingId, Guid>>(call.ArgAt<IReadOnlyCollection<BookingId>>(0).ToDictionary(id => id, _ => slot.Id.Value)));
            var slots = Substitute.For<IScheduleSlotRepository>();
            slots.GetByIdsAsync(Studio, Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ScheduleSlot>>([slot]));
            services.AddSingleton(bookingSlots);
            services.AddSingleton(slots);
            services.AddScoped<GetSlotsByIdsQueryHandler>();
            services.AddSingleton(Connections);
            services.AddSingleton(credentials);
            services.AddSingleton(deeplinks);
            services.AddSingleton(Substitute.For<IMonobankTerminalApiClient>());
            services.AddScoped<StartMonobankTerminalRefundHandler>();
            services.AddScoped<RemindToPayHandler>();
            Orders.FindBySubjectRefAsync(Studio, Order.CurrentSubjectRef, Arg.Any<CancellationToken>()).Returns(Order);
            // A store per unit of work, as the real one is (a DbContext per scope), in place of the one shared double.
            if (perScopeOrders is not null)
                services.AddScoped(_ => perScopeOrders(this));
            Scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        }

        private Payment Cash()
        {
            var payment = Payment.Create(Studio, Order.Id, Order.ClientId, $"order-{Guid.NewGuid():N}", 50000, "Йога", kind: SettlementKind.Cash);
            payment.Accept("cash", Now);
            return payment;
        }

        private Payment Terminal()
        {
            var payment = Payment.Create(Studio, Order.Id, Order.ClientId, $"order-{Guid.NewGuid():N}", 50000, "Йога", SettlementKind.Charge, provider: PaymentProvider.MonobankTerminal);
            payment.InitiatePosCharge(new PosOperationToken(payment.Id.Value.ToString("D")), Now);
            payment.MarkPosChargeCompleted("bank-ref", Now);
            return payment;
        }

        public HostPaymentClient ClientOf(PlatformActorId signedIn) => new(Scopes, Circuit(signedIn));
    }

    [Fact]
    public async Task ThePayee_ReturnsTheirRefund()
    {
        var m = new Money();

        var result = await m.ClientOf(m.Teacher).SettleRefundAsync(Studio.Value, m.Payment.Id.Value, null, "host_settled", CancellationToken.None);

        Assert.Equal(HostSettleRefundResult.ConfirmedInCash, result.Result);
        Assert.Equal(PaymentStatus.Refunded, m.Payment.Status);
    }

    [Fact]
    public async Task AnyoneElse_IsRefusedOnAPractitionersOrder_AndNothingMoves()
    {
        var m = new Money();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            m.ClientOf(PlatformActorId.New()).SettleRefundAsync(Studio.Value, m.Payment.Id.Value, null, "host_settled", CancellationToken.None));

        Assert.Equal("payment.actor_not_payee", refused.Message);
        Assert.Equal(PaymentStatus.RefundOwed, m.Payment.Status);
    }

    [Fact]
    public async Task OnTheStudiosOwnOrder_ThePersonAtTheKeysStillActsAsTheStudio()
    {
        var m = new Money(studiosOwn: true);

        var result = await m.ClientOf(PlatformActorId.New()).SettleRefundAsync(Studio.Value, m.Payment.Id.Value, null, "host_settled", CancellationToken.None);

        Assert.Equal(HostSettleRefundResult.ConfirmedInCash, result.Result);
        Assert.Equal(PaymentStatus.Refunded, m.Payment.Status);
    }

    [Fact]
    public async Task ThePayee_ReadsTheCreditOfTheirOrder_AndRecordsItsReturn_AndNobodyElseDoes()
    {
        var m = new Money(twice: true);
        var theirs = m.ClientOf(m.Teacher);
        var strangers = m.ClientOf(PlatformActorId.New());

        var credit = await theirs.GetCreditAsync(Studio.Value, m.Order.Id.Value, CancellationToken.None);

        Assert.Equal(-50000, credit!.OutstandingKopecks);
        Assert.Equal(ClassEnd, credit.ClassEndUtc);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            strangers.RecordRefundAsync(Studio.Value, m.Order.Id.Value, 50000, "returned_by_host", "actor", CancellationToken.None));
        Assert.Equal("payment.actor_not_payee", refused.Message);
        await theirs.RecordRefundAsync(Studio.Value, m.Order.Id.Value, 50000, "returned_by_host", "actor", CancellationToken.None);
        await m.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.Kind == SettlementKind.Refund), Arg.Any<CancellationToken>());
    }

    // «Нагадати» of the practitioner's own «не оплачено» row. Who acts is the signed-in person, never the id the sheet passes along.
    [Fact]
    public async Task ThePayee_RemindsThePayerOfTheirOrder_AndNobodyElseDoes()
    {
        var m = new Money(unpaid: true);
        var stranger = PlatformActorId.New();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            m.ClientOf(stranger).RemindAsync(Studio.Value, m.Order.CurrentSubjectRef, m.Teacher, CancellationToken.None));

        Assert.Equal("payment.actor_not_payee", refused.Message);
        Assert.Null(m.Order.LastReminderRequestedAt);

        await m.ClientOf(m.Teacher).RemindAsync(Studio.Value, m.Order.CurrentSubjectRef, m.Teacher, CancellationToken.None);

        Assert.NotNull(m.Order.LastReminderRequestedAt);
    }

    // The reminder's 24 h limit is read under the order's lock. A store that already holds the order hands the same instance back after the lock, with the values of before it — so the unit of work that takes the
    // lock must not have read the order first.
    [Fact]
    public async Task TheRemindersUnitOfWork_ReadsTheOrderOnlyAfterItsLock()
    {
        var calls = new List<List<string>>();
        var m = new Money(unpaid: true, perScopeOrders: money =>
        {
            var log = new List<string>();
            calls.Add(log);
            var orders = Substitute.For<IOrderRepository>();
            orders.LockSubjectAsync(Studio, money.Order.CurrentSubjectRef, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("lock"); return Task.CompletedTask; });
            orders.FindBySubjectRefAsync(Studio, money.Order.CurrentSubjectRef, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("read"); return Task.FromResult<Order?>(money.Order); });
            return orders;
        });

        await m.ClientOf(m.Teacher).RemindAsync(Studio.Value, m.Order.CurrentSubjectRef, m.Teacher, CancellationToken.None);

        Assert.Equal(["lock", "read"], Assert.Single(calls, log => log.Contains("lock")));
    }

    [Fact]
    public async Task TheRecordedReturnsUnitOfWork_ReadsTheOrderOnlyAfterItsLock()
    {
        var calls = new List<List<string>>();
        var m = new Money(twice: true, perScopeOrders: money => LoggingStore(money, calls));

        await m.ClientOf(m.Teacher).RecordRefundAsync(Studio.Value, m.Order.Id.Value, 50000, "returned_by_host", "actor", CancellationToken.None);

        Assert.Equal(["lock", "read"], Assert.Single(calls, log => log.Contains("lock")));
    }

    [Fact]
    public async Task ReturningOneOfAMergeDoublePayment_ReadsTheOrderOnlyAfterItsLock()
    {
        var calls = new List<List<string>>();
        var m = new Money(twice: true);
        var services = MergeServices(m);
        services.AddScoped(_ => LoggingStore(m, calls));
        var scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

        await new MergeDoublePaidClient(scopes, TimeProvider.System, Circuit(m.Teacher)).ReturnOneAsync(Studio.Value, m.Order.Id.Value, CancellationToken.None);

        Assert.Equal(["lock", "read"], Assert.Single(calls, log => log.Contains("lock")));
    }

    // One store per unit of work, as the real one is, writing down in what order it was asked for the lock and for the order.
    private static IOrderRepository LoggingStore(Money money, List<List<string>> calls)
    {
        var log = new List<string>();
        calls.Add(log);
        var orders = Substitute.For<IOrderRepository>();
        orders.LockOrderAsync(Studio, money.Order.Id, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("lock"); return Task.CompletedTask; });
        orders.FindAsync(money.Order.Id, Studio, Arg.Any<CancellationToken>()).Returns(_ => { log.Add("read"); return Task.FromResult<Order?>(money.Order); });
        return orders;
    }

    [Fact]
    public async Task OnTheStudiosOwnOrder_ThePersonAtTheKeysRemindsAsTheStudio()
    {
        var m = new Money(studiosOwn: true, unpaid: true);

        await m.ClientOf(PlatformActorId.New()).RemindAsync(Studio.Value, m.Order.CurrentSubjectRef, PlatformActorId.New(), CancellationToken.None);

        Assert.NotNull(m.Order.LastReminderRequestedAt);
    }

    [Fact]
    public async Task APractitionersOrder_ShowsNoStudioContact_ToAnyone()
    {
        var m = new Money(twice: true);

        Assert.Null(await m.ClientOf(m.Teacher).GetOrderContactAsync(Studio.Value, m.Order.Id.Value, m.Teacher, CancellationToken.None));
    }

    [Fact]
    public void TheActingParty_IsThePayeeOnlyForThatVeryPerson()
    {
        var m = new Money();

        Assert.Equal(m.Order.Payee, PractitionerMoney.ActingParty(Studio, m.Order, m.Teacher));
        Assert.Equal(ConnectionOwner.Studio(Studio), PractitionerMoney.ActingParty(Studio, m.Order, PlatformActorId.New()));
        Assert.Equal(ConnectionOwner.Studio(Studio), PractitionerMoney.ActingParty(Studio, m.Order, null));
        Assert.Equal(ConnectionOwner.Studio(Studio), PractitionerMoney.ActingParty(Studio, null, m.Teacher));
    }

    // #11727 — the terminal refund acts as the payee too, and hands a practitioner's phone back to no page: the return page reads only the studio's payments.
    [Fact]
    public void ATerminalHandoff_NamesTheReturnPage_OnlyForTheStudio()
    {
        var m = new Money();

        Assert.Null(PractitionerMoney.TerminalReturnUrlBase(m.Order.Payee, "https://example.test/return"));
        Assert.Equal("https://example.test/return", PractitionerMoney.TerminalReturnUrlBase(ConnectionOwner.Studio(Studio), "https://example.test/return"));
    }

    // The refusal and the way past it are told apart by the next check: the payee reaches the connection, a stranger is stopped at the payee.
    [Fact]
    public async Task ATerminalRefund_IsStartedInThePayeesName_AndNobodyElses()
    {
        var m = new Money(onTerminal: true);

        var strangers = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            m.ClientOf(PlatformActorId.New()).StartTerminalRefundAsync(Studio.Value, m.Payment.Id.Value, "host_settled", "https://example.test/cb", null, CancellationToken.None));
        var theirs = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            m.ClientOf(m.Teacher).StartTerminalRefundAsync(Studio.Value, m.Payment.Id.Value, "host_settled", "https://example.test/cb", null, CancellationToken.None));

        Assert.Equal("payment.actor_not_payee", strangers.Message);
        Assert.Equal("payment.terminal_refund_rrn_unavailable", theirs.Message);
        await m.Connections.Received(1).FindAsync(m.Order.Payee, PaymentProvider.MonobankTerminal, Arg.Any<CancellationToken>());
    }

    private static ServiceCollection MergeServices(Money m)
    {
        var items = Substitute.For<IActionItemRepository>();
        items.GetOpenBySubjectAsync(Arg.Any<ActionItemType>(), Arg.Any<ActionItemSubjectKind>(), Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<ActionItem>>([]));
        var services = new ServiceCollection();
        services.AddSingleton(m.Payments);
        services.AddSingleton(m.Orders);
        services.AddSingleton(items);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<MarkMergeDuplicateRefundOwedHandler>();
        services.AddScoped<ResolveActionItemsHandler>();
        return services;
    }

    [Fact]
    public async Task ReturningOneOfAMergeDoublePayment_IsThePayees()
    {
        var m = new Money(twice: true);
        var scopes = MergeServices(m).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new MergeDoublePaidClient(scopes, TimeProvider.System, Circuit(PlatformActorId.New())).ReturnOneAsync(Studio.Value, m.Order.Id.Value, CancellationToken.None));
        var returned = await new MergeDoublePaidClient(scopes, TimeProvider.System, Circuit(m.Teacher)).ReturnOneAsync(Studio.Value, m.Order.Id.Value, CancellationToken.None);

        Assert.Equal("payment.actor_not_payee", refused.Message);
        Assert.Equal(nameof(PaymentStatus.RefundOwed), returned.Status);
    }
}
