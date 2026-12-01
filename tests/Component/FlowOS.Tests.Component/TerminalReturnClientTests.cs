// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11731 (INV-PAY-040) — the read behind the page the terminal hands the phone back to. A practitioner payee has no tenant claim of the hall, so their own money is found by
// payee; everything else is found under the signed-in studio and told to its host. Knowing the id is never enough.
public sealed class TerminalReturnClientTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2099, 1, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Host = PlatformActorId.New();
    private static readonly PlatformActorId Member = PlatformActorId.New();

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (TerminalReturnClient Client, Payment Payment) Money(ConnectionOwner payee, bool refund = false)
    {
        var order = Order.Create(Studio, payee, PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 50000, "Йога", Now);
        var payment = Payment.Create(Studio, order.Id, order.ClientId, $"order-{Guid.NewGuid():N}", 50000, "Йога",
            refund ? SettlementKind.Refund : SettlementKind.Charge, provider: PaymentProvider.MonobankTerminal);
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Studio, Arg.Any<CancellationToken>()).Returns(payment);
        payments.GetByPayeeInWindowAsync(Arg.Any<ConnectionOwner>(), Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Payment>>(call.ArgAt<ConnectionOwner>(0) == payee ? [payment] : []));
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(order);
        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.IsHostOfTenantAsync(Studio, Host, Arg.Any<CancellationToken>()).Returns(true);
        var services = new ServiceCollection();
        services.AddSingleton(payments);
        services.AddSingleton(orders);
        services.AddSingleton(hosts);
        return (new TerminalReturnClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new FixedClock()), payment);
    }

    private static PlatformActorId Actor(string who) => who switch { "teacher" => Teacher, "host" => Host, _ => Member };

    // The renter signs in with no claim of the hall studio, or with the claim of a studio of their own: either way the money is theirs by payee.
    [Theory]
    [InlineData("teacher", false, true)]
    [InlineData("teacher", true, true)]
    [InlineData("host", true, false)]
    [InlineData("member", true, false)]
    [InlineData("member", false, false)]
    public async Task APractitionersCharge_IsToldToThatPractitionerAlone(string who, bool hallClaim, bool told)
    {
        var (client, payment) = Money(ConnectionOwner.Practitioner(Teacher));

        var view = await client.ReadAsync(hallClaim ? Studio : null, payment.Id.Value, Actor(who), CancellationToken.None);

        Assert.Equal(told ? new TerminalReturnView(payment.Status.ToString(), IsRefund: false, ReadAsPayee: true) : null, view);
    }

    [Theory]
    [InlineData("host", true, true)]
    [InlineData("host", false, false)]
    [InlineData("teacher", true, false)]
    [InlineData("member", true, false)]
    public async Task AStudiosCharge_IsToldToAHostOfTheSignedInStudio(string who, bool claim, bool told)
    {
        var (client, payment) = Money(ConnectionOwner.Studio(Studio));

        var view = await client.ReadAsync(claim ? Studio : null, payment.Id.Value, Actor(who), CancellationToken.None);

        Assert.Equal(told ? new TerminalReturnView(payment.Status.ToString(), IsRefund: false, ReadAsPayee: false) : null, view);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefundAttempt_IsToldAsARefund(bool practitioner)
    {
        var (client, payment) = Money(practitioner ? ConnectionOwner.Practitioner(Teacher) : ConnectionOwner.Studio(Studio), refund: true);

        var view = await client.ReadAsync(Studio, payment.Id.Value, practitioner ? Teacher : Host, CancellationToken.None);

        Assert.True(view?.IsRefund);
    }

    [Fact]
    public async Task AnUnknownId_IsAnsweredWithNothing()
    {
        var (client, _) = Money(ConnectionOwner.Practitioner(Teacher));

        Assert.Null(await client.ReadAsync(Studio, Guid.NewGuid(), Teacher, CancellationToken.None));
    }
}
