// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3637 / #5582 — an attempt already opened under an order's reference is not a dead end: it is the checkout the
/// payer walked away from, and it is handed back rather than minted again (the provider reference is unique per
/// tenant, so a second one cannot be created anyway). Extracted from EventDetailClient's booking checkout for
/// #6362's walk-in checkout, so the two cannot drift.
/// </summary>
internal static class CheckoutResumption
{
    public abstract record Outcome
    {
        /// <summary>The open attempt, handed back.</summary>
        public sealed record Resumed(OnlineCheckoutResult Checkout) : Outcome;

        /// <summary>An attempt is still live at the provider but nothing stored can be handed back — wait.</summary>
        public sealed record StillLive : Outcome;

        /// <summary>No attempt to resume; the re-read status decides whether a new checkout may open.</summary>
        public sealed record Proceed(PaymentStatusView Status) : Outcome;
    }

    public static async Task<Outcome> TryResumeAsync(
        IServiceProvider sp, TenantId tenantId, string orderId, PaymentStatusView existing,
        string liqPayCallbackUrl, string returnUrl, CancellationToken cancellationToken)
    {
        if (!existing.CanResumeCheckout)
            return new Outcome.Proceed(existing);

        // #5047 — null means "nothing to resume": a missing/placeholder credential, or a monobank attempt, which
        // ResumeLiqPayCheckoutHandler declines rather than mis-resolving a LiqPay credential for it.
        var resumed = await sp.GetRequiredService<ResumeLiqPayCheckoutHandler>().HandleAsync(
            new ResumeLiqPayCheckoutQuery(tenantId, orderId, liqPayCallbackUrl, returnUrl),
            cancellationToken).ConfigureAwait(false);
        if (resumed is not null)
            return new Outcome.Resumed(OnlineCheckoutResult.FromLiqPay(resumed));

        // #5582 follow-up — monobank's hosted page is a URL it minted once; ResumeMonobankCheckoutHandler hands back
        // that SAME page from Payment.MonobankPageUrl.
        var monoResumed = await sp.GetRequiredService<ResumeMonobankCheckoutHandler>()
            .HandleAsync(new ResumeMonobankCheckoutQuery(tenantId, orderId), cancellationToken).ConfigureAwait(false);
        if (monoResumed is not null)
            return new Outcome.Resumed(new OnlineCheckoutResult(
                PaymentProvider.Monobank, monoResumed.PaymentId, LiqPayData: null, LiqPaySignature: null, monoResumed.PageUrl));

        // Nothing stored to resume — a row written before MonobankPageUrl existed, or the attempt moved off Pending
        // since `existing` was read. Ask monobank about THIS attempt now: true means it is still genuinely live at
        // the provider (or there was nothing monobank-Pending to ask about), and there is still nothing to hand back.
        var stillLive = await sp.GetRequiredService<ReconcileMonobankInvoicesHandler>()
            .ReconcileNowAsync(tenantId, orderId, cancellationToken).ConfigureAwait(false);
        if (stillLive)
            return new Outcome.StillLive();

        // The reconciliation may have SETTLED the order (a lost callback that actually succeeded) rather than merely
        // expiring the attempt — re-read rather than assume "expired", so that case refuses a second charge.
        var reread = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, orderId), cancellationToken).ConfigureAwait(false);
        return new Outcome.Proceed(reread);
    }
}
