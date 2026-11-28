// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#11619 — «Повернути» on a payment the host took by hand: what the host is told once it is recorded, with no refund provider at all.</summary>
public sealed class HostPaymentClientRefundByHandTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Moment = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("cash", HostSettleRefundResult.ConfirmedInCash)]
    [InlineData("pos", HostSettleRefundResult.Confirmed)]
    [InlineData("online", HostSettleRefundResult.Confirmed)]
    public async Task UnderTheSameWay_AHandTakenPayment_IsConfirmed_AndNamesCashOnlyWhenItWasCash(string takenBy, HostSettleRefundResult expected)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 50000, "Йога", Moment);
        var payment = Payment.Create(Tenant, order.Id, order.ClientId, $"order-{Guid.NewGuid():N}", 50000, "Йога", kind: SettlementKind.Cash);
        payment.Accept(takenBy, Moment);
        payment.MarkRefundOwed("booking.cancelled", Moment);

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(payment);
        payments.GetByOrderAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([payment]));
        payments.TrySaveConcurrentlyAsync(payment, Arg.Any<CancellationToken>()).Returns(true);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(order);

        var services = new ServiceCollection();
        services.AddSingleton(payments);
        services.AddSingleton(orders);
        services.AddSingleton(Substitute.For<ITenantPaymentPolicyRepository>());
        services.AddSingleton<IRefundProviderRegistry>(new RefundProviderRegistry([]));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<SettleRefundHandler>();
        services.AddScoped<RefundByChosenWayHandler>();
        var client = new HostPaymentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new ServiceCollection().BuildServiceProvider());

        var result = await client.SettleRefundAsync(Tenant.Value, payment.Id.Value, amountKopecks: null, "host_settled", "host-1", CancellationToken.None);

        Assert.Equal(expected, result);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }
}
