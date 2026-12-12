// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4477/#4531 (DEC-093) — the purchase path for the one paid tier, priced by BillingPeriod. Creates the
// subject's Subscription row at the chosen period and returns where the browser must go to enter its card
// (#5162 — the acquirer is not named here, and the destination is its answer, not this handler's).
// Subscription.StartTrial creates the row for a first purchase and Subscription.BeginResubscription re-arms
// an existing LAPSED one (#5364); either way ReconcileBillingWebhookHandler's existing Capture-purpose branch
// attaches the card and Activates it — exactly the same path a card-replacement capture already takes, and
// the only door through which Pro is ever granted.
//
// #4890 — this is also the acceptance point: buying a public offer IS accepting it, so the editions in
// force are snapshotted onto the row in the SAME transaction that creates it.
// AcceptedTermsShown is what the buyer was actually told they were accepting. It is required, not
// optional: a caller that cannot say what it displayed cannot conclude a contract, and making it
// omittable would leave exactly the silent-divergence hole this issue is about.
public sealed record StartSubscriptionPurchaseCommand(
    SubscriptionSubject Subject,
    BillingPeriod Period,
    string? ResultUrl,
    IReadOnlyList<AcceptedTermsEdition> AcceptedTermsShown,
    PlatformActorId StartedBy,
    // #12756 — null without analytics consent.
    CheckoutVisitor? Visitor = null);

public sealed class StartSubscriptionPurchaseHandler
{
    // Bridges the gap between "row created" and "hosted-capture callback lands" — StartTrial requires a
    // positive trial length, but this is never relied on to auto-convert: a Conversion charge needs a
    // payment method, which this subject has none of until the capture succeeds. A subject who abandons
    // checkout simply stays Trialing with no card, same as any other never-converted trial today; a subject
    // whose checkout the acquirer REFUSED gets no row at all (#11995).
    private static readonly TimeSpan BridgeTrialLength = TimeSpan.FromDays(1);

    private readonly ISubscriptionRepository _subscriptions;
    private readonly IBillingProvider _provider;
    private readonly IBillingReceiptEmailResolver _receiptEmails;
    private readonly IAcceptedTermsResolver _acceptedTerms;
    private readonly SubscriptionChargeOptions _options;

    public StartSubscriptionPurchaseHandler(
        ISubscriptionRepository subscriptions,
        IBillingProvider provider,
        IBillingReceiptEmailResolver receiptEmails,
        IAcceptedTermsResolver acceptedTerms,
        SubscriptionChargeOptions options)
    {
        _subscriptions = subscriptions;
        _provider = provider;
        _receiptEmails = receiptEmails;
        _acceptedTerms = acceptedTerms;
        _options = options;
    }

    public async Task<HostedCheckout> HandleAsync(
        StartSubscriptionPurchaseCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // #5364 — the question is "does this subject HOLD Pro right now", not "does a row exist". Those are
        // different questions and they disagree on exactly the subjects this refusal was stranding: a
        // Suspended, Cancelled or trial-expired row grants nothing, and refusing it left the subject with no
        // path to Pro on any surface. Measured on staging, both real studio tenants sat in it.
        var existing = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false);
        // #11972 — except a live Pro that may be extended (owner, 02.12: «якщо Pro діє, його можна продовжити»): a trial with or
        // without a card, or a paid subscription. PastDue and a free-for-good grant are still refused here.
        var extends = existing is not null && existing.CanExtend(now);
        // #12386 — a payment does not lift the operator's suspension, so none is asked for.
        if (existing is { SuspendedByOperator: true })
            throw new InvalidOperationException("platform.subscription.suspended_by_operator");
        if (existing is not null && existing.GrantsPro(now) && !extends)
            throw new InvalidOperationException("platform.subscription.already_exists");
        // #12369 — asked here as well as in BeginResubscription, so no checkout is opened at the acquirer for a purchase that will be refused.
        if (existing is { ChargeInitiatedAt: not null } && !extends)
            throw new InvalidOperationException("platform.subscription.charge_already_in_flight");

        // #4890 — resolved BEFORE the row is created, so a purchase can never be committed without the
        // evidence of what was accepted. Refused rather than sold under unnameable terms: the offer is the
        // contract, and selling with no published edition to point at is the defect this closes, not an
        // edge case to degrade through. The REQUIRED set is checked here rather than trusted from the
        // resolver — the resolver fetches, this handler decides what a sale needs.
        var accepted = await _acceptedTerms.ResolveInForceAsync(cancellationToken).ConfigureAwait(false);
        if (SubscriptionAcceptedTerms.Required.Any(k => accepted.All(d => d.Kind != k)))
            throw new InvalidOperationException("platform.subscription.terms_not_published");

        // The disclosure and the evidence must describe the same editions, and the ONLY moment that can be
        // established is this one. A circuit that rendered "ed. 3" hours ago is not evidence that ed. 3 is
        // still in force — a deploy publishing ed. 4 in between is an ordinary event, not a race. Refusing
        // here sends the buyer back to a page that re-reads; recording silently would forge the disclosure.
        if (!ShowsExactly(command.AcceptedTermsShown, accepted))
            throw new InvalidOperationException("platform.subscription.terms_changed");

        // Minted before the acquirer is asked and the row saved, so the acceptance and the order it settles under commit
        // together — the record must be able to say WHICH payment concluded the contract, not merely that one was started.
        var orderId = BillingOrderReference.New(
            extends ? BillingChargePurpose.Extension : BillingChargePurpose.Capture, command.Subject, command.Period).ToOrderId();

        // #11995 — the acquirer is asked BEFORE anything is saved. A first purchase's row starts on a bridge trial, which
        // grants Pro; saved first, a refused or unconfigured acquirer left the subject a day of Pro for a sale that never
        // began. Asking first is safe: the capture callback can only follow the buyer's payment on the page this returns.
        var receiptEmail = await _receiptEmails.ResolveAsync(command.Subject, cancellationToken).ConfigureAwait(false);
        var context = new BillingChargeContext(
            Amount: SubscriptionPlanPricing.PriceFor(command.Subject.Kind, command.Period),
            Description: _options.Description,
            OrderId: orderId,
            ServerCallbackUrl: _options.ServerCallbackUrl,
            ResultUrl: command.ResultUrl,
            ReceiptEmail: receiptEmail);
        var checkout = await _provider.CreateHostedCaptureAsync(context, cancellationToken).ConfigureAwait(false);

        // A first purchase creates the row on a bridge trial; a repeat purchase re-arms the row the subject
        // already has. Both are activated by the SAME capture callback — the difference is only which door the
        // row came through.
        Subscription subscription;
        if (existing is null)
        {
            subscription = Subscription.StartTrial(command.Subject, SubscriptionPlan.Pro, command.Period, now, BridgeTrialLength);
            await _subscriptions.AddAsync(subscription, cancellationToken).ConfigureAwait(false);
        }
        else if (extends)
        {
            subscription = existing;
            subscription.BeginExtension(command.Period, now);
        }
        else
        {
            subscription = existing;
            subscription.BeginResubscription(command.Period, now);
        }

        subscription.RecordTermsAcceptance(accepted, orderId, now, command.StartedBy);
        subscription.RecordCheckoutVisitor(orderId, command.Visitor, command.StartedBy);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return checkout;
    }

    // Set equality on (kind, version) — order is a rendering concern, membership and edition are not.
    private static bool ShowsExactly(
        IReadOnlyList<AcceptedTermsEdition> shown, IReadOnlyList<AcceptedLegalDocument> inForce)
        => shown.Count == inForce.Count
           && inForce.All(d => shown.Any(s => s.Kind == d.Kind && s.Version == d.Version));
}
