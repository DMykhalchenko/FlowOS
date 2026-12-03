// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12088 (INV-PAY-040) — on a class in a rented hall the order is owed to the teacher, under the hall's tenant. The four keys of the debt and the
// payment sheets act as whoever is signed in and is the order's payee: the teacher gets through, the hall's host is refused, as on the sibling keys.
public sealed class HostPaymentClientPayeeTests
{
    private static readonly TenantId Hall = TenantId.New();
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly PlatformActorId HallHost = new(Guid.NewGuid());
    private static readonly DateTimeOffset Moment = new(2026, 12, 3, 18, 0, 0, TimeSpan.Zero);

    private sealed class Rig
    {
        public required HostPaymentClient Client { get; init; }
        public required Order Order { get; init; }
        public required Payment Pending { get; init; }
        public required IPaymentRepository Payments { get; init; }
    }

    private static Rig Build(PlatformActorId signedIn, bool studioPayee = false)
    {
        var order = Order.Create(Hall, studioPayee ? ConnectionOwner.Studio(Hall) : ConnectionOwner.Practitioner(Teacher), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 40000, "Йога", Moment);
        var pending = Payment.Create(Hall, order.Id, order.ClientId, $"{order.CurrentSubjectRef}:desk:9", 40000, "Йога", kind: SettlementKind.Cash);

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(pending.Id, Hall, Arg.Any<CancellationToken>()).Returns(pending);
        payments.GetByOrderAsync(order.Id, Hall, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([]));
        payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Hall, Arg.Any<CancellationToken>()).Returns(order);
        orders.FindBySubjectRefAsync(Hall, order.CurrentSubjectRef, Arg.Any<CancellationToken>()).Returns(order);

        var services = new ServiceCollection();
        services.AddSingleton(payments);
        services.AddSingleton(orders);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<OrderProvisioner>();
        services.AddScoped<RecordOfflinePaymentHandler>();
        services.AddScoped<AcceptPaymentHandler>();
        services.AddScoped<HideDebtHandler>();
        services.AddScoped<DismissUnpaidOrderHandler>();
        services.AddScoped<WriteOffRemainderHandler>();
        var circuit = new ServiceCollection();
        circuit.AddSingleton<AuthenticationStateProvider>(new FixedAuthStateProvider(Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId, signedIn.Value.ToString())], "test"))))));

        return new Rig
        {
            Client = new HostPaymentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), circuit.BuildServiceProvider()),
            Order = order,
            Pending = pending,
            Payments = payments,
        };
    }

    [Fact]
    public async Task RecordOffline_ByTheTeacherWhoIsThePayee_RecordsTheCash()
    {
        var rig = Build(Teacher);

        await rig.Client.RecordOfflineAsync(Hall.Value, rig.Order.ClientId.Value, rig.Order.CurrentSubjectRef, 40000, "Йога", "cash", "Олена", CancellationToken.None);

        await rig.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.OrderId == rig.Order.Id && p.Kind == SettlementKind.Cash), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Accept_ByTheTeacherWhoIsThePayee_AcceptsThePayment()
    {
        var rig = Build(Teacher);

        await rig.Client.AcceptAsync(Hall.Value, rig.Pending.Id.Value, "cash", CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, rig.Pending.Status);
    }

    [Fact]
    public async Task HideDebt_ByTheTeacherWhoIsThePayee_TakesItOffTheList()
    {
        var rig = Build(Teacher);

        await rig.Client.HideDebtAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None);

        Assert.NotNull(rig.Order.HostHiddenAt);
    }

    [Fact]
    public async Task DismissDebt_ByTheTeacherWhoIsThePayee_VoidsTheOrder()
    {
        var rig = Build(Teacher);

        await rig.Client.DismissDebtAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None);

        Assert.True(rig.Order.IsVoided);
    }

    [Fact]
    public async Task EachKey_ByTheHallsHost_IsRefused_AndNothingMoves()
    {
        var rig = Build(HallHost);

        await AssertRefusedAsync(rig.Client.RecordOfflineAsync(Hall.Value, rig.Order.ClientId.Value, rig.Order.CurrentSubjectRef, 40000, "Йога", "cash", "Олена", CancellationToken.None));
        await AssertRefusedAsync(rig.Client.AcceptAsync(Hall.Value, rig.Pending.Id.Value, "cash", CancellationToken.None));
        await AssertRefusedAsync(rig.Client.HideDebtAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None));
        await AssertRefusedAsync(rig.Client.DismissDebtAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None));

        await rig.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        Assert.Equal(PaymentStatus.Pending, rig.Pending.Status);
        Assert.Null(rig.Order.HostHiddenAt);
        Assert.False(rig.Order.IsVoided);
    }

    // The hall's own order stays the studio's to act on: the host signed in passes every key.
    [Fact]
    public async Task EachKey_ByTheHallsHost_OnTheHallsOwnOrder_GoesThrough()
    {
        var rig = Build(HallHost, studioPayee: true);

        await rig.Client.RecordOfflineAsync(Hall.Value, rig.Order.ClientId.Value, rig.Order.CurrentSubjectRef, 40000, "Йога", "cash", "Олена", CancellationToken.None);
        await rig.Client.AcceptAsync(Hall.Value, rig.Pending.Id.Value, "cash", CancellationToken.None);
        await rig.Client.HideDebtAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None);
        await rig.Client.DismissDebtAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None);

        await rig.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.OrderId == rig.Order.Id && p.Kind == SettlementKind.Cash), Arg.Any<CancellationToken>());
        Assert.Equal(PaymentStatus.Accepted, rig.Pending.Status);
        Assert.NotNull(rig.Order.HostHiddenAt);
        Assert.True(rig.Order.IsVoided);
    }

    // DEC-430 (#12087) — the write-off of a remainder is the payee's too.
    [Fact]
    public async Task WriteOffRemainder_ByTheTeacherWhoIsThePayee_WritesOffWhatIsOwed()
    {
        var rig = Build(Teacher);

        await rig.Client.WriteOffRemainderAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None);

        await rig.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.OrderId == rig.Order.Id && p.Kind == SettlementKind.WriteOff && p.AmountKopecks == 40000), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteOffRemainder_ByTheHallsHost_IsRefusedOnTheTeachersOrder_AndGoesThroughOnItsOwn(bool studioPayee)
    {
        var rig = Build(HallHost, studioPayee);

        var write = rig.Client.WriteOffRemainderAsync(Hall.Value, rig.Order.Id.Value, CancellationToken.None);

        if (studioPayee)
        {
            await write;
            await rig.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.Kind == SettlementKind.WriteOff), Arg.Any<CancellationToken>());
        }
        else
        {
            await AssertRefusedAsync(write);
            await rig.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        }
    }

    // #12087 (D52-X61) — the feed's sheet writes off by the booking's subject reference; the same payee rule holds on that path.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WriteOffRemainderOfSubject_GoesThroughForThePayeeOnly(bool hallHost)
    {
        var rig = Build(hallHost ? HallHost : Teacher);

        var write = rig.Client.WriteOffRemainderOfSubjectAsync(Hall.Value, rig.Order.CurrentSubjectRef, CancellationToken.None);

        if (hallHost)
        {
            await AssertRefusedAsync(write);
            await rig.Payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        }
        else
        {
            await write;
            await rig.Payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.OrderId == rig.Order.Id && p.Kind == SettlementKind.WriteOff && p.AmountKopecks == 40000), Arg.Any<CancellationToken>());
        }
    }

    [Fact]
    public async Task WriteOffRemainderOfSubject_ForASubjectWithNoOrder_IsNotFound()
    {
        var rig = Build(Teacher);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.WriteOffRemainderOfSubjectAsync(Hall.Value, $"booking-{Guid.NewGuid()}", CancellationToken.None));

        Assert.Equal("payment.order_not_found", ex.Message);
    }

    private static async Task AssertRefusedAsync(Task action)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => action);
        Assert.Equal("payment.actor_not_payee", ex.Message);
    }
}
