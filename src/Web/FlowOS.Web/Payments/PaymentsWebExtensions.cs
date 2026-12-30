// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

/// <summary>The host-only registrations of the Payments area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class PaymentsWebExtensions
{
    public static IServiceCollection AddPaymentsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Payments.IStudentPaymentHistoryClient, FlowOS.Web.Payments.StudentPaymentHistoryClient>();

        // #5622 — the event card's "did you pay for this" mark; a lighter read than EventDetailClient's
        // GetBookingPaymentStateAsync (no slot reload per row).
        services.AddScoped<FlowOS.Web.Payments.IBookingPaymentMarkClient, FlowOS.Web.Payments.BookingPaymentMarkClient>();

        // #6336 — the checkout step for the Telegram bot and the public JSON booking API.
        services.AddScoped<FlowOS.Web.Payments.SelfServiceBookingCheckout>();

        services.AddScoped<FlowOS.Web.Payments.IMembershipExtensionPaymentClient, FlowOS.Web.Payments.MembershipExtensionPaymentClient>();

        // #4638 — the one policy that decides whether a payment bills a CRM client or its linked platform actor.
        services.AddScoped<FlowOS.Web.Payments.IPaymentPayerResolver, FlowOS.Web.Payments.PaymentPayerResolver>();
        // #8074 — what a class booked a moment ago costs, less the coupon of the client.
        services.AddScoped<FlowOS.Web.Payments.BookingCouponCharge>();

        services.AddScoped<FlowOS.Web.Payments.IOnlinePaymentLimitReminderClient, FlowOS.Web.Payments.OnlinePaymentLimitReminderClient>();

        services.AddScoped<FlowOS.Web.Payments.ITerminalReturnClient, FlowOS.Web.Payments.TerminalReturnClient>();

        // #6443 — resolves an admin-picked class occurrence to a ClassPaymentSubject for /admin/payments/checkout.
        services.AddScoped<FlowOS.Web.Payments.IClassCheckoutClient, FlowOS.Web.Payments.ClassCheckoutClient>();

        // #6488 — lists an admin-picked client's own placed-but-unsettled Shop orders for /admin/payments/checkout.
        services.AddScoped<FlowOS.Web.Payments.IStudentShopOrderClient, FlowOS.Web.Payments.StudentShopOrderClient>();
        services.AddScoped<FlowOS.Web.Payments.IShopOrderCheckoutClient, FlowOS.Web.Payments.ShopOrderCheckoutClient>();

        // #10670 — «Посилання на оплату»: the one place a payment link is made (the sheet; the old page «Нова оплата» is removed in the next layer).
        services.AddScoped<FlowOS.Web.Payments.IPayLinkClient, FlowOS.Web.Payments.PayLinkClient>();

        services.AddScoped<FlowOS.Web.Payments.PayerPushActorResolver>();

        // #5625 — reminds the client who abandoned an online checkout: 1h after the attempt, then 12h before the
        // booked class starts, then silence. ReconcileMonobankInvoicesHandler is already registered by the
        // Payments module (MonobankInvoiceReconciliationWorker's own dependency).
        services.AddScoped<FlowOS.Web.Payments.PaymentReminderSweeper>();

        return services;
    }
}
