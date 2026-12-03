// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #11731 (INV-PAY-040) — the status of a terminal charge is told to the party the money belongs to: the practitioner payee alone, and a studio's money to a host of that studio. Knowing the id is not enough.
public sealed class HostPaymentClientTerminalStatusTests
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2099, 1, 7, 9, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Teacher = PlatformActorId.New();
    private static readonly PlatformActorId Host = PlatformActorId.New();
    private static readonly PlatformActorId Member = PlatformActorId.New();

    private sealed class SignedIn(PlatformActorId actor) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.PlatformActorId, actor.Value.ToString())], "test"))));
    }

    private static (IServiceScopeFactory Scopes, Payment Payment) Money(ConnectionOwner payee)
    {
        var order = Order.Create(Studio, payee, PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 50000, "Йога", Now);
        var payment = Payment.Create(Studio, order.Id, order.ClientId, $"order-{Guid.NewGuid():N}", 50000, "Йога", SettlementKind.Charge, provider: PaymentProvider.MonobankTerminal);
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Studio, Arg.Any<CancellationToken>()).Returns(payment);
        payments.FindOrderIdAsync(payment.Id, Studio, Arg.Any<CancellationToken>()).Returns(payment.OrderId); // #12069: read before the order's lock
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(order);
        var hosts = Substitute.For<ITenantHostResolver>();
        hosts.IsHostOfTenantAsync(Studio, Host, Arg.Any<CancellationToken>()).Returns(true);
        var services = new ServiceCollection();
        services.AddSingleton(payments);
        services.AddSingleton(orders);
        services.AddSingleton(hosts);
        return (services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), payment);
    }

    private static HostPaymentClient ClientOf(IServiceScopeFactory scopes, PlatformActorId? signedIn) =>
        new(scopes, signedIn is { } actor ? new ServiceCollection().AddSingleton<AuthenticationStateProvider>(new SignedIn(actor)).BuildServiceProvider() : null);

    [Theory]
    [InlineData("teacher", true)]
    [InlineData("host", false)]
    [InlineData("member", false)]
    [InlineData("nobody", false)]
    public async Task APractitionersCharge_IsToldToThatPractitionerAlone(string who, bool told)
    {
        var (scopes, payment) = Money(ConnectionOwner.Practitioner(Teacher));

        var status = await ClientOf(scopes, Actor(who)).GetTerminalChargeStatusAsync(Studio.Value, payment.Id.Value, CancellationToken.None);

        Assert.Equal(told ? payment.Status.ToString() : null, status);
    }

    [Theory]
    [InlineData("host", true)]
    [InlineData("teacher", false)]
    [InlineData("member", false)]
    [InlineData("nobody", false)]
    public async Task AStudiosCharge_IsToldToAHostOfThatStudio(string who, bool told)
    {
        var (scopes, payment) = Money(ConnectionOwner.Studio(Studio));

        var status = await ClientOf(scopes, Actor(who)).GetTerminalChargeStatusAsync(Studio.Value, payment.Id.Value, CancellationToken.None);

        Assert.Equal(told ? payment.Status.ToString() : null, status);
    }

    private static PlatformActorId? Actor(string who) => who switch { "teacher" => Teacher, "host" => Host, "member" => Member, _ => null };
}
