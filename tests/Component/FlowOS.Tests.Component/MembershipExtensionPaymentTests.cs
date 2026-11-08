// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #9826 (D52-M5) — the payment of a membership EXTENSION: the order carries both ids, and a settlement records the extension as paid once.
public sealed class MembershipExtensionPaymentTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid MembershipRef = Guid.NewGuid();
    private static readonly Guid Extension = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2026, 11, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheOrderRef_CarriesBothIds_AndReadsBack_EvenAfterARetrySuffix()
    {
        var orderId = MembershipExtensionOrderId.For(MembershipRef, Extension);

        Assert.True(MembershipExtensionOrderId.TryParse(orderId, out var membership, out var extension));
        Assert.Equal((MembershipRef, Extension), (membership, extension));

        Assert.True(MembershipExtensionOrderId.TryParse(orderId + ":retry:ab12", out membership, out extension));
        Assert.Equal((MembershipRef, Extension), (membership, extension));
    }

    [Theory]
    [InlineData("")]
    [InlineData("booking-3f2a")]
    [InlineData("membership-purchase-6c1d2a6e-7f3b-4b8e-9c55-2f1f9d3b7a10")]
    [InlineData("membership-extension-not-guids")]
    public void ARefThatIsNotAnExtensions_IsNotMine(string orderId)
    {
        Assert.False(MembershipExtensionOrderId.TryParse(orderId, out _, out _));
    }

    private (MembershipExtensionPaidOnMonobankHandler Handler, IMembershipExtensionPaymentRepository Recorded, Guid PaymentId) Arrange(string orderRef, bool membershipExists = true)
    {
        var payment = Payment.Create(Tenant, OrderId.New(), PaymentClientId.ForCrmClient(Guid.NewGuid()), orderRef, 160_000, "Продовження");
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Tenant, Arg.Any<CancellationToken>()).Returns(payment);

        var memberships = Substitute.For<IMembershipRepository>();
        memberships.FindAsync(Arg.Any<MembershipId>(), Tenant, Arg.Any<CancellationToken>())
            .Returns(membershipExists ? FlowOS.Modules.Memberships.Domain.Aggregates.Membership.Create(Tenant, MembershipClientId.New(), "8 занять", 8, Day.AddDays(-5), Day.AddDays(20)) : null);

        var recorded = Substitute.For<IMembershipExtensionPaymentRepository>();
        recorded.FindAsync(Arg.Any<MembershipExtensionId>(), Tenant, Arg.Any<CancellationToken>()).Returns((MembershipExtensionPayment?)null);

        var handler = new MembershipExtensionPaidOnMonobankHandler(
            new RecordMembershipExtensionPaymentHandler(memberships, recorded), payments, NullLogger<MembershipExtensionPaidOnMonobankHandler>.Instance);
        return (handler, recorded, payment.Id.Value);
    }

    private static OutboxMessage Message(string orderRef, Guid paymentId) =>
        OutboxMessage.For(
            Tenant,
            typeof(MonobankPaymentCompleted).FullName!,
            JsonSerializer.Serialize(new MonobankPaymentCompleted(Tenant, new PaymentId(paymentId), orderRef, new MonobankInvoiceId("inv-1"), Day)),
            Day);

    [Fact]
    public async Task ASettlementOfAnExtensionOrder_RecordsTheExtensionPaid_WithThePaymentsAmount()
    {
        var orderRef = MembershipExtensionOrderId.For(MembershipRef, Extension);
        var (handler, recorded, paymentId) = Arrange(orderRef);

        await handler.HandleAsync(Message(orderRef, paymentId), CancellationToken.None);

        await recorded.Received(1).AddAsync(
            Arg.Is<MembershipExtensionPayment>(p => p.Id == new MembershipExtensionId(Extension) && p.AmountKopecks == 160_000),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ASettlementOfAnotherKindOfOrder_IsLeftAlone()
    {
        var orderRef = "booking-" + Guid.NewGuid();
        var (handler, recorded, paymentId) = Arrange(orderRef);

        await handler.HandleAsync(Message(orderRef, paymentId), CancellationToken.None);

        await recorded.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task ASettlementOfAMembershipThatIsNotThisTenants_RecordsNothing()
    {
        var orderRef = MembershipExtensionOrderId.For(MembershipRef, Extension);
        var (handler, recorded, paymentId) = Arrange(orderRef, membershipExists: false);

        await handler.HandleAsync(Message(orderRef, paymentId), CancellationToken.None);

        await recorded.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }
}
