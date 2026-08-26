// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4477 — DEC-088's purchase path for Старт/Бізнес. Creates the subject's Subscription row at the chosen
// paid plan and returns the signed hosted-capture request the browser posts to LiqPay. No new domain
// transition: Subscription.StartTrial creates the row, and ReconcileBillingWebhookHandler's existing
// Capture-purpose branch (untouched by this task) attaches the card and Activates it — exactly the same
// path a card-replacement capture already takes. Розвиток/Pro purchase stays out of scope (#3185's
// grandfather trial already covers existing Pro subjects) and is refused here, not silently accepted.
public sealed record StartSubscriptionPurchaseCommand(SubscriptionSubject Subject, SubscriptionPlan Plan, string? ResultUrl);

public sealed class StartSubscriptionPurchaseHandler
{
    // Bridges the gap between "row created" and "hosted-capture callback lands" — StartTrial requires a
    // positive trial length, but this is never relied on to auto-convert: a Conversion charge needs a
    // payment method, which this subject has none of until the capture succeeds. A subject who abandons
    // checkout simply stays Trialing with no card, same as any other never-converted trial today.
    private static readonly TimeSpan BridgeTrialLength = TimeSpan.FromDays(1);

    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingProvider _provider;
    private readonly IBillingReceiptEmailResolver _receiptEmails;
    private readonly SubscriptionChargeOptions _options;

    public StartSubscriptionPurchaseHandler(
        ISubscriptionRepository subscriptions,
        IBillingProvider provider,
        IBillingReceiptEmailResolver receiptEmails,
        SubscriptionChargeOptions options)
    {
        _subscriptions = subscriptions;
        _provider = provider;
        _receiptEmails = receiptEmails;
        _options = options;
    }

    public async Task<BillingProviderRequest> HandleAsync(
        StartSubscriptionPurchaseCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (command.Plan is not (SubscriptionPlan.Starter or SubscriptionPlan.Business))
            throw new InvalidOperationException("platform.subscription.plan_not_purchasable");

        if (await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException("platform.subscription.already_exists");

        var subscription = Subscription.StartTrial(command.Subject, command.Plan, now, BridgeTrialLength);
        await _subscriptions.AddAsync(subscription, cancellationToken).ConfigureAwait(false);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var receiptEmail = await _receiptEmails.ResolveAsync(command.Subject, cancellationToken).ConfigureAwait(false);
        var orderId = BillingOrderReference.New(BillingChargePurpose.Capture, command.Subject).ToOrderId();
        var context = new BillingChargeContext(
            Amount: SubscriptionPlanPricing.MonthlyPriceFor(command.Plan),
            Description: _options.Description,
            OrderId: orderId,
            ServerCallbackUrl: _options.ServerCallbackUrl,
            ResultUrl: command.ResultUrl,
            ReceiptEmail: receiptEmail);

        return _provider.BuildHostedCaptureRequest(context);
    }
}
