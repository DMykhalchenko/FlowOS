// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #7600 (DEC-329 S2) — «Повернути» is offered only where a refund of the payment can be made.
public sealed class GetRefundAvailabilityTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static async Task<string?> AskAsync(
        PaymentProvider provider, bool takenByHand = false, bool owed = true, RefundDestination? chosen = null, bool cashAccepted = true)
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, $"booking-{Guid.NewGuid():N}", 10000, "Хатха-йога", Now);
        var payment = Payment.Create(Tenant, order.Id, Client, $"order-{Guid.NewGuid():N}", 10000, "Хатха-йога", provider: provider);
        if (takenByHand)
            payment.Accept("cash", Now);
        else
            payment.MarkCompleted("callback", Now);
        if (owed)
            payment.MarkRefundOwed("booking.cancelled", Now);

        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(payment.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(payment);
        payments.GetByOrderAsync(order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([payment]));
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(order);
        var policies = Substitute.For<ITenantPaymentPolicyRepository>();
        if (chosen is { } way)
        {
            var policy = TenantPaymentPolicy.Create(Tenant, PaymentTimingPolicy.Off, Now);
            policy.SetRefundDestination(way, Now);
            policy.SetCashAccepted(cashAccepted, Now);
            policies.FindByTenantAsync(Tenant, Arg.Any<CancellationToken>()).Returns(policy);
        }

        var liqPay = Substitute.For<IRefundProvider>();
        liqPay.Provider.Returns(PaymentProvider.LiqPay);
        var handler = new GetRefundAvailabilityHandler(payments, orders, policies, new RefundProviderRegistry([liqPay]));
        return await handler.HandleAsync(new GetRefundAvailabilityQuery(Tenant, payment.Id), CancellationToken.None);
    }

    [Fact]
    public async Task ARailWithARefundProvider_CanBeRefunded() => Assert.Null(await AskAsync(PaymentProvider.LiqPay));

    [Fact]
    public async Task TheTapToPhoneRail_CanBeRefunded_ThroughItsTerminal() => Assert.Null(await AskAsync(PaymentProvider.MonobankTerminal));

    [Fact]
    public async Task ARailWithNoRefundProvider_CannotBeRefunded_AndTheReasonIsTheRefusalsOwnCode()
        => Assert.Equal(DomainErrorCodes.Payment.RefundProviderUnsupported, await AskAsync(PaymentProvider.PrivatBankTerminal));

    [Fact]
    public async Task ARailWithNoRefundProvider_CanBeRefunded_WhenTheStudioReturnsInCash()
        => Assert.Null(await AskAsync(PaymentProvider.PrivatBankTerminal, chosen: RefundDestination.Cash, cashAccepted: true));

    [Fact]
    public async Task APaymentTakenByHand_CanBeRefunded_WhateverTheProviderItWasMeantFor()
        => Assert.Null(await AskAsync(PaymentProvider.PrivatBankTerminal, takenByHand: true));

    [Fact]
    public async Task APaymentThatIsNotOwedBack_AsksNothing() => Assert.Null(await AskAsync(PaymentProvider.PrivatBankTerminal, owed: false));
}
