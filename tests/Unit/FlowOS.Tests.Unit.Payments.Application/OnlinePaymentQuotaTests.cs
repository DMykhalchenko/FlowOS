// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Quotas;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// D52-X66 / DEC-433 (#12216) — the monthly online-payment limit that replaces the Pro gate on a NEW online order, behind Release.Platform.ProLimits.
public sealed class OnlinePaymentQuotaTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly PlatformActorId Teacher = new(Guid.Parse("33333333-3333-3333-3333-333333333333"));
    private static readonly ConnectionOwner Studio = ConnectionOwner.Studio(Tenant);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    // 2026-12-15 12:00 Kyiv: the December window is [2026-11-30T22:00Z, 2026-12-31T22:00Z).
    private static readonly DateTimeOffset MidDecember = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FixedZone(TimeZoneInfo zone) : IPaymentsTimeZone
    {
        public TimeZoneInfo Zone { get; } = zone;
    }

    private sealed record Setup(IPaymentRepository Counted, IPlanQuotaQuery Limits, OnlinePaymentQuota Quota);

    private static Setup NewSetup(bool flagOn = true, int? limit = 20, int used = 0, bool isPro = false, DateTimeOffset? now = null)
    {
        var counted = Substitute.For<IPaymentRepository>();
        counted.CountOnlineTakenByPayeeInWindowAsync(Arg.Any<ConnectionOwner>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(used);

        var limits = Substitute.For<IPlanQuotaQuery>();
        limits.LimitAsync(Arg.Any<TenantId>(), QuotaKind.OnlinePaymentsPerMonth, Arg.Any<CancellationToken>()).Returns(limit);
        limits.LimitAsync(Arg.Any<PlatformActorId>(), QuotaKind.OnlinePaymentsPerMonth, Arg.Any<CancellationToken>()).Returns(limit);

        var entitlements = Substitute.For<IProEntitlementQuery>();
        entitlements.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(isPro);
        entitlements.IsProAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(isPro);

        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(ReleaseFlags.PlatformProLimits).Returns(flagOn);

        var quota = new OnlinePaymentQuota(counted, flags, entitlements, limits, new FixedZone(Kyiv), new FixedClock(now ?? MidDecember));
        return new Setup(counted, limits, quota);
    }

    private static CreateMonobankInvoiceHandler Monobank(OnlinePaymentQuota quota, SeedablePaymentRepository payments, SeedableOrderRepository orders, out OnlineCheckoutConnectionRepository connections)
    {
        connections = new OnlineCheckoutConnectionRepository();
        connections.SeedConnected(Studio, PaymentProvider.Monobank);
        return new CreateMonobankInvoiceHandler(
            payments, new OrderProvisioner(orders), new FakeMonobankApiClient(),
            new OnlineCheckoutCredentialResolver(connections), connections, new OnlineCheckoutAlwaysProEntitlement(), quota);
    }

    private static GenerateLiqPayCheckoutHandler LiqPay(OnlinePaymentQuota quota, SeedablePaymentRepository payments, SeedableOrderRepository orders)
    {
        var connections = new OnlineCheckoutConnectionRepository();
        connections.SeedConnected(Studio, PaymentProvider.LiqPay);
        return new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new OnlineCheckoutSignatureService(),
            new OnlineCheckoutCredentialResolver(connections), new OnlineCheckoutAlwaysProEntitlement(),
            NullLogger<GenerateLiqPayCheckoutHandler>.Instance, quota);
    }

    private static CreateMonobankInvoiceCommand MonobankCommand(string orderId) =>
        new(Tenant, Client, orderId, 10000, "Class", "https://wh", "https://ret");

    private static GenerateLiqPayCheckoutCommand LiqPayCommand(string orderId) =>
        new(Tenant, Studio, Client, orderId, 10000, "Class", "https://cb", "https://ret");

    [Fact]
    public async Task FlagOff_NonProPayee_NewOrder_IsStillRefusedWithProRequired()
    {
        var s = NewSetup(flagOn: false, used: 0, isPro: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => s.Quota.EnsureNewOnlineOrderAllowedAsync(Studio, onSiteAlternative: true, CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
        await s.Counted.DidNotReceiveWithAnyArgs().CountOnlineTakenByPayeeInWindowAsync(default!, default, default, default);
    }

    [Fact]
    public async Task FlagOn_NonProPayeeUnderTheLimit_OpensANewMonobankOrder()
    {
        var s = NewSetup(used: 19);
        var payments = new SeedablePaymentRepository();
        var handler = Monobank(s.Quota, payments, new SeedableOrderRepository(), out _);

        var result = await handler.HandleAsync(MonobankCommand("mono-19"), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    [Fact]
    public async Task FlagOn_NonProPayeeAtTheLimit_NewMonobankOrder_IsRefusedBeforeAnyInvoice()
    {
        var s = NewSetup(used: 20);
        var payments = new SeedablePaymentRepository();
        var handler = Monobank(s.Quota, payments, new SeedableOrderRepository(), out _);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(MonobankCommand("mono-20"), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_payments", ex.Message);
        Assert.Empty(await payments.GetByTenantAsync(Tenant, null, 0, 100, CancellationToken.None));
    }

    [Fact]
    public async Task FlagOn_NonProPayeeAtTheLimit_NewLiqPayOrder_IsRefused()
    {
        var s = NewSetup(used: 20);
        var handler = LiqPay(s.Quota, new SeedablePaymentRepository(), new SeedableOrderRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(LiqPayCommand("lp-20"), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_payments", ex.Message);
    }

    // D52-X66b — a payer who cannot pay on site is not refused at the limit: the payment goes through and is counted past it.
    [Fact]
    public async Task FlagOn_AtTheLimit_NoOnSiteAlternative_NewMonobankOrder_GoesThrough()
    {
        var s = NewSetup(used: 20);
        var payments = new SeedablePaymentRepository();
        var handler = Monobank(s.Quota, payments, new SeedableOrderRepository(), out _);

        await handler.HandleAsync(MonobankCommand("mono-prepay") with { OnSiteAlternative = false }, CancellationToken.None);

        Assert.Single(await payments.GetByTenantAsync(Tenant, null, 0, 100, CancellationToken.None));
    }

    [Fact]
    public async Task FlagOn_AtTheLimit_NoOnSiteAlternative_NewLiqPayOrder_GoesThrough()
    {
        var s = NewSetup(used: 20);
        var payments = new SeedablePaymentRepository();
        var handler = LiqPay(s.Quota, payments, new SeedableOrderRepository());

        await handler.HandleAsync(LiqPayCommand("lp-prepay") with { OnSiteAlternative = false }, CancellationToken.None);

        Assert.Single(await payments.GetByTenantAsync(Tenant, null, 0, 100, CancellationToken.None));
    }

    // The dispatcher every door calls hands the payer's on-site answer to the rail it picks: refused with an on-site way, through without one.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task FlagOn_AtTheLimit_TheDispatcherPassesTheOnSiteAnswerToTheRail(bool onSiteAlternative, bool refused)
    {
        var s = NewSetup(used: 20);
        var payments = new SeedablePaymentRepository();
        var orders = new SeedableOrderRepository();
        var monobank = Monobank(s.Quota, payments, orders, out var connections);
        var dispatcher = new GenerateOnlineCheckoutHandler(connections, LiqPay(s.Quota, payments, orders), monobank);
        var command = new GenerateOnlineCheckoutCommand(
            Tenant, Studio, Client, "dispatch-" + onSiteAlternative, 10000, "Class", "https://cb", "https://wh", "https://ret",
            OnSiteAlternative: onSiteAlternative);

        var ex = await Record.ExceptionAsync(() => dispatcher.HandleAsync(command, CancellationToken.None));

        Assert.Equal(refused, ex is InvalidOperationException { Message: "platform.quota_exceeded.online_payments" });
        Assert.Equal(refused ? 0 : 1, (await payments.GetByTenantAsync(Tenant, null, 0, 100, CancellationToken.None)).Count);
    }

    // The on-site input lifts the limit only: with the flag off a payee without Pro is refused whatever the payer can do.
    [Fact]
    public async Task FlagOff_NoOnSiteAlternative_NonProPayee_IsStillRefusedWithProRequired()
    {
        var s = NewSetup(flagOn: false, isPro: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => s.Quota.EnsureNewOnlineOrderAllowedAsync(Studio, onSiteAlternative: false, CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
    }

    [Fact]
    public async Task FlagOn_NonProPayeeUnderTheLimit_OpensANewLiqPayOrder()
    {
        var s = NewSetup(used: 3);
        var handler = LiqPay(s.Quota, new SeedablePaymentRepository(), new SeedableOrderRepository());

        var result = await handler.HandleAsync(LiqPayCommand("lp-3"), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // DEC-433 item 4 — a started payment always completes: an order with an online attempt already made (here a failed one) is payable whatever the
    // month's count says.
    [Fact]
    public async Task FlagOn_AtTheLimit_AnOrderWithAnOnlineAttempt_StaysPayable()
    {
        var s = NewSetup(used: 25);
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = Order.Create(Tenant, Studio, Client, "mono-started", 10000, "Class", MidDecember);
        await orders.AddAsync(order, CancellationToken.None);
        var failed = Payment.Create(Tenant, order.Id, Client, "mono-started", 10000, "Class", provider: PaymentProvider.Monobank);
        failed.MarkFailed("declined", "callback", MidDecember);
        await payments.AddAsync(failed, CancellationToken.None);
        var handler = Monobank(s.Quota, payments, orders, out _);

        var result = await handler.HandleAsync(MonobankCommand("mono-started"), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
        await s.Counted.DidNotReceiveWithAnyArgs().CountOnlineTakenByPayeeInWindowAsync(default!, default, default, default);
    }

    // Booking, shop and membership orders are provisioned from the outbox before anyone pays, so «the order exists» is the ordinary case: with no
    // online attempt on it the limit still holds, on both rails (review of #12243).
    [Fact]
    public async Task FlagOn_AtTheLimit_AnOrderProvisionedBeforePayment_NewMonobankAttempt_IsRefused()
    {
        var s = NewSetup(used: 20);
        var orders = new SeedableOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, Studio, Client, "mono-provisioned", 10000, "Class", MidDecember), CancellationToken.None);
        var payments = new SeedablePaymentRepository();
        var handler = Monobank(s.Quota, payments, orders, out _);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(MonobankCommand("mono-provisioned"), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_payments", ex.Message);
        Assert.Empty(await payments.GetByTenantAsync(Tenant, null, 0, 100, CancellationToken.None));
    }

    [Fact]
    public async Task FlagOn_AtTheLimit_AnOrderProvisionedBeforePayment_NewLiqPayAttempt_IsRefused()
    {
        var s = NewSetup(used: 20);
        var orders = new SeedableOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, Studio, Client, "lp-provisioned", 10000, "Class", MidDecember), CancellationToken.None);
        var handler = LiqPay(s.Quota, new SeedablePaymentRepository(), orders);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(LiqPayCommand("lp-provisioned"), CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_payments", ex.Message);
    }

    // A cash receipt on the order is not an online attempt: it does not exempt the order from the limit.
    [Fact]
    public void ACashRowIsNotAnOnlineAttempt()
    {
        var order = Order.Create(Tenant, Studio, Client, "cash", 10000, "Class", MidDecember);
        var cash = Payment.Create(Tenant, order.Id, Client, "cash", 10000, "Class", kind: SettlementKind.Cash);
        var terminal = Payment.Create(Tenant, order.Id, Client, "pos", 10000, "Class", provider: PaymentProvider.MonobankTerminal);
        var online = Payment.Create(Tenant, order.Id, Client, "lp", 10000, "Class", provider: PaymentProvider.LiqPay);

        Assert.False(OnlinePaymentQuota.IsOnlineAttempt(cash));
        Assert.False(OnlinePaymentQuota.IsOnlineAttempt(terminal));
        Assert.True(OnlinePaymentQuota.IsOnlineAttempt(online));
    }

    // Flag off: an order that exists is payable exactly as before, whatever its attempts (the Pro gate only ever looked at a new order).
    [Fact]
    public async Task FlagOff_NonProPayee_AnOrderProvisionedBeforePayment_StaysPayable()
    {
        var s = NewSetup(flagOn: false, isPro: false);
        var orders = new SeedableOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, Studio, Client, "mono-off", 10000, "Class", MidDecember), CancellationToken.None);
        var handler = Monobank(s.Quota, new SeedablePaymentRepository(), orders, out _);

        var result = await handler.HandleAsync(MonobankCommand("mono-off"), CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // Pro (any paid plan) answers «no limit» with null, so nothing is counted at all.
    [Fact]
    public async Task FlagOn_PayeeWithNoLimit_IsNeverCounted()
    {
        var s = NewSetup(limit: null, used: 500);

        await s.Quota.EnsureNewOnlineOrderAllowedAsync(Studio, onSiteAlternative: true, CancellationToken.None);
        var reading = await s.Quota.ReadAsync(Studio, CancellationToken.None);

        Assert.Null(reading.Limit);
        Assert.False(reading.IsReached);
        await s.Counted.DidNotReceiveWithAnyArgs().CountOnlineTakenByPayeeInWindowAsync(default!, default, default, default);
    }

    // A teacher without a space is limited as a person: the limit is asked by actor, never by a tenant.
    [Fact]
    public async Task TeacherPayee_IsLimitedByActor()
    {
        var s = NewSetup(used: 20);
        var teacher = ConnectionOwner.Practitioner(Teacher);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => s.Quota.EnsureNewOnlineOrderAllowedAsync(teacher, onSiteAlternative: true, CancellationToken.None));

        Assert.Equal("platform.quota_exceeded.online_payments", ex.Message);
        await s.Limits.Received(1).LimitAsync(Teacher, QuotaKind.OnlinePaymentsPerMonth, Arg.Any<CancellationToken>());
        await s.Limits.DidNotReceive().LimitAsync(Arg.Any<TenantId>(), Arg.Any<QuotaKind>(), Arg.Any<CancellationToken>());
        await s.Counted.Received(1).CountOnlineTakenByPayeeInWindowAsync(teacher, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    // The calendar month in the studio zone: 2026-12-31 23:30 UTC is already 1 January in Kyiv, so January is counted and ends at its own local midnight.
    [Fact]
    public async Task TheMonthIsTheLocalCalendarMonth()
    {
        var s = NewSetup(used: 0, now: new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero));

        var reading = await s.Quota.ReadAsync(Studio, CancellationToken.None);

        var januaryStarts = new DateTimeOffset(2026, 12, 31, 22, 0, 0, TimeSpan.Zero);
        var februaryStarts = new DateTimeOffset(2027, 1, 31, 22, 0, 0, TimeSpan.Zero);
        await s.Counted.Received(1).CountOnlineTakenByPayeeInWindowAsync(Studio, januaryStarts, februaryStarts, Arg.Any<CancellationToken>());
        Assert.Equal(februaryStarts, reading.MonthEnds);
        // The day the host is told is the LOCAL one: 1 February in Kyiv, although the instant is still 31 January in UTC.
        Assert.Equal(new DateOnly(2027, 2, 1), reading.ResetsOn);
    }

    // A month that holds the clock change (Kyiv springs forward on the last Sunday of March) still starts where March began and ends where April begins.
    [Fact]
    public async Task AMonthWithAClockChange_EndsAtTheNextLocalMidnight()
    {
        var s = NewSetup(used: 0, now: new DateTimeOffset(2027, 3, 20, 12, 0, 0, TimeSpan.Zero));

        await s.Quota.ReadAsync(Studio, CancellationToken.None);

        await s.Counted.Received(1).CountOnlineTakenByPayeeInWindowAsync(
            Studio,
            new DateTimeOffset(2027, 2, 28, 22, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2027, 3, 31, 21, 0, 0, TimeSpan.Zero),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(15, false, false)]
    [InlineData(16, true, false)]
    [InlineData(19, true, false)]
    [InlineData(20, false, true)]
    [InlineData(23, false, true)]
    public void TheWarningStartsAt80PercentAndEndsWhenTheLimitIsReached(int used, bool near, bool reached)
    {
        var reading = new OnlinePaymentQuotaReading(20, used, MidDecember);

        Assert.Equal(near, reading.IsNear);
        Assert.Equal(reached, reading.IsReached);
    }
}
