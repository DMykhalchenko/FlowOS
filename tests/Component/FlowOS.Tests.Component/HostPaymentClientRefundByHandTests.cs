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
    [InlineData("cash", 0, HostSettleRefundResult.ConfirmedInCash)]
    [InlineData("pos", 0, HostSettleRefundResult.Confirmed)]
    [InlineData("online", 0, HostSettleRefundResult.Confirmed)]
    [InlineData("cash", 20000, HostSettleRefundResult.ConfirmedInCash)] // #11670 — a part was recorded as returned earlier: only the rest goes back now.
    public async Task UnderTheSameWay_AHandTakenPayment_IsConfirmed_AndNamesCashOnlyWhenItWasCash(string takenBy, long returnedEarlier, HostSettleRefundResult expected)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 50000, "Йога", Moment);
        var payment = Payment.Create(Tenant, order.Id, order.ClientId, $"order-{Guid.NewGuid():N}", 50000, "Йога", kind: SettlementKind.Cash);
        payment.Accept(takenBy, Moment);
        List<Payment> ledger = [payment];
        if (returnedEarlier > 0)
            ledger.Add(Payment.CreateRecordedRefund(Tenant, order.Id, payment, returnedEarlier, $"{payment.ProviderOrderRef}:refund:earlier", "host_recorded", "host-1", Moment));
        payment.MarkRefundOwed("booking.cancelled", Moment);

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(payment);
        payments.FindOrderIdAsync(payment.Id, Tenant, Arg.Any<CancellationToken>()).Returns(payment.OrderId); // #12069: read before the order's lock
        payments.GetByOrderAsync(order.Id, Tenant, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>(ledger));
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

        Assert.Equal(new HostSettleRefund(expected, 50000 - returnedEarlier), result);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
    }
}
