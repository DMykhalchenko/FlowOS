// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Shop.Application.Commands;

namespace FlowOS.Web.Payments;

public sealed class ShopOrderConfirmOnPaymentCompletedHandler : ShopOrderConfirmOnSettlementHandler
{
    public ShopOrderConfirmOnPaymentCompletedHandler(OrderProvisioner provisioner, IPaymentRepository payments, ConfirmOrderHandler confirm)
        : base(provisioner, payments, confirm)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentCompleted).FullName!;
}
