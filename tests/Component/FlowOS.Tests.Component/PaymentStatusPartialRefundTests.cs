// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Payments;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X69a (#12188) — a seat moved to a cheaper class has its difference owed back; the seat itself stays paid, so neither the space's roster nor the person's card may read it as refunded.
public sealed class PaymentStatusPartialRefundTests
{
    private static readonly DateTimeOffset Now = new(2031, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();

    private static async Task<PaymentStatusView> StatusAfterAsync(string reason, long? owedKopecks)
    {
        const string subject = "booking-partial";
        var order = Order.Create(Studio, ConnectionOwner.Studio(Studio), PaymentClientId.ForCrmClient(Guid.NewGuid()), subject, 25_000, "Hatha", Now);
        var charge = Payment.Create(Studio, order.Id, order.ClientId, subject, 30_000, "Hatha");
        charge.MarkCompleted("{}", Now);
        charge.MarkRefundOwed(reason, Now, owedKopecks);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(Studio, subject, Arg.Any<CancellationToken>()).Returns(Task.FromResult<Order?>(order));
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(order.Id, Studio, Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<Payment>>([charge]));

        return await new GetPaymentStatusByOrderIdQueryHandler(payments, orders).HandleAsync(new GetPaymentStatusByOrderIdQuery(Studio, subject), CancellationToken.None);
    }

    [Fact]
    public async Task AChargeOwedBackForTheDifferenceOnly_StillReadsAsAPaidSeat()
    {
        var status = await StatusAfterAsync(RefundOwedReason.TransferDifference, 5_000);

        Assert.Equal(PaymentStatus.Completed, status.Status);
        Assert.Equal(BookingPaymentMark.Paid, BookingPaymentMarkClient.Resolve(status));
    }

    [Fact]
    public async Task AChargeOwedBackInFull_StillReadsAsRefunded()
    {
        var status = await StatusAfterAsync(RefundOwedReason.BookingCancelled, null);

        Assert.Equal(PaymentStatus.RefundOwed, status.Status);
        Assert.Equal(BookingPaymentMark.Refunded, BookingPaymentMarkClient.Resolve(status));
    }
}
