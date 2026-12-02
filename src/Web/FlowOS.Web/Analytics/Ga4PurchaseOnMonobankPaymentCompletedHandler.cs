// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Web.Analytics;

/// <summary>#11962 — a monobank payment completed: the GA4 purchase of a consented checkout.</summary>
internal sealed class Ga4PurchaseOnMonobankPaymentCompletedHandler(
    IPaymentRepository payments, IOrderRepository orders, Ga4ConversionSender sender, ILogger<Ga4PurchaseOnMonobankPaymentCompletedHandler> logger)
    : Ga4PurchaseOnOnlinePaymentHandler(payments, orders, sender, logger)
{
    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
