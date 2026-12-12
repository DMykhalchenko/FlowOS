// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Access;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Billing;

// The subject's own read of its PLATFORM subscription (the «Підписка» settings body, #3221/3184a). Platform
// billing only — never the client→studio acquiring context (page-canon §76). One client serves both subjects:
// a practitioner (PlatformActorId) now, a studio (TenantId) in the Studio surface slice.
//
// A NON-null result is always returned: Free is a first-class shown state (a subject with no Subscription row
// IS the free/core product, Subscription.cs:11), never a "not found" that the caller must reinterpret. A read
// FAILURE is an exception the body turns into its error state — so the body never has to tell "free" apart
// from "load failed", the single distinction the surface most easily gets wrong.
public interface ISubscriptionBillingClient
{
    Task<SubscriptionBillingView> GetForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // The Studio subject (#3231/3184b) — the tenant's own platform subscription, read from /admin/settings.
    Task<SubscriptionBillingView> GetForTenantAsync(TenantId tenant, CancellationToken cancellationToken);

    // #4477/#4531 (DEC-093) — starts the purchase flow for the one paid tier, priced by BillingPeriod, for
    // the studio subject (PlanComparisonBody on /admin/settings/billing/plans) and returns the signed
    // hosted-capture request the page posts to LiqPay. Never activates anything itself: the subscription is
    // Server-authoritative until ReconcileBillingWebhookHandler's callback lands. The practitioner subject buys through
    // StartPurchaseForPractitionerAsync below, from /practitioner/settings/billing/plans (#11976).
    // acceptedTermsShown is what the caller's surface DISPLAYED as the terms being accepted. The handler
    // refuses if it no longer matches what is in force, so a checkout that sat open across a new offer
    // publication cannot record an edition the buyer never saw.
    Task<SubscriptionPurchaseResult> StartPurchaseForTenantAsync(
        TenantId tenant, PlatformActorId buyer, BillingPeriod period, string? resultUrl,
        IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken);

    // #11976 — the same purchase for a teacher's own subscription (SubscriptionSubject.Practitioner), priced at the practitioner rate.
    Task<SubscriptionPurchaseResult> StartPurchaseForPractitionerAsync(
        PlatformActorId actor, BillingPeriod period, string? resultUrl,
        IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken);

    // D52-X66b (1), #12216 — the trial starts only when the person chooses «Спробувати Pro» on «Тариф». Returns null on success (a trial was
    // granted) or the error code: the owner-only refusal for a studio, `subscription.trial_unavailable` when the subject has had a subscription
    // already (a lapsed trial is never re-granted). The default answers «unavailable», so a fake that never offers the key needs no body.
    Task<string?> StartTrialForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        => Task.FromResult<string?>(DomainErrorCodes.Subscription.TrialUnavailable);

    Task<string?> StartTrialForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => Task.FromResult<string?>(DomainErrorCodes.Subscription.TrialUnavailable);

    // #4482 — schedules cancellation (Subscription.ScheduleCancellation): access continues until the
    // current period/trial ends, then the finalize sweep applies the terminal Cancel(). Mirrors the two Get
    // methods above, one per subject.
    Task<SubscriptionCancellationResult> RequestCancellationForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken);
    Task<SubscriptionCancellationResult> RequestCancellationForTenantAsync(TenantId tenant, CancellationToken cancellationToken);

    // #6084 — the self-service counterpart SetSignerIdentityCommand's own doc comment names: the subject
    // (not an operator) names who signs on its behalf, settable more than once. Mirrors the two
    // RequestCancellation methods above, one per subject. On success the caller (SubscriptionSettingsBody)
    // is expected to also call ISigningClient's backfill methods — this method only writes the identity,
    // it never re-drives a deferred signing request itself (SubscriptionBillingClient has no dependency on
    // ISigningDocumentRenderer/ISignedArtifactStore, and DomainSignerIdentity has no view of DocumentSigningRequest).
    Task<SignerIdentityResult> SetSignerIdentityForPractitionerAsync(
        PlatformActorId actor, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken);
    Task<SignerIdentityResult> SetSignerIdentityForTenantAsync(
        TenantId tenant, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken);

    // #4890 — the editions a purchase started RIGHT NOW would be concluded under, so the checkout can name
    // them before the buyer accepts. Deliberately the same resolver the purchase records from, not a second
    // read of the same documents: a checkout that displayed one edition while the row recorded another would
    // be worse evidence than none. Empty means no offer is in force — the purchase would be refused.
    Task<IReadOnlyList<AcceptedTermsEdition>> GetTermsInForceAsync(CancellationToken cancellationToken);
}


// #4477 — either where the buyer's browser must go to enter its card, or a domain error key
// (Success=false) the page localizes — the plan is not purchasable, or the subject already has a
// subscription (nothing to purchase; the existing «Підписка» body already reflects its state).
//
// #5162 — the destination is carried whole (HostedCheckout) rather than unpacked into LiqPay's two signed
// fields. It used to be (CheckoutData, CheckoutSignature), which only an acquirer that signs a blob can
// fill, so the page could render nothing else and named liqpay.ua itself to render that.
public sealed record SubscriptionPurchaseResult(bool Success, string? ErrorCode, HostedCheckout? Checkout)
{
    public static SubscriptionPurchaseResult Ok(HostedCheckout checkout) => new(true, null, checkout);

    public static SubscriptionPurchaseResult Fail(string errorCode) => new(false, errorCode, null);
}

public sealed record SubscriptionCancellationResult(bool Success, string? ErrorCode);

// #6084 — SetSignerIdentityCommand's own two refusals: no subscription for this subject (a caller-bug
// guard, same reasoning RequestCancellationResult's NotFound carries — this client is only ever reached
// from a surface that already loaded the subject's own view) and Status == Cancelled (nothing left to
// sign for, same reasoning GrantDiscount refuses there). Neither is user-facing prose in this slice —
// mirrors the Subscription module's own "no localization needed" convention for invalid_transition.
public sealed record SignerIdentityResult(bool Success, string? ErrorCode);

// The lifecycle state the «Підписка» body renders — a Web-owned projection of Subscription.Status plus the
// Free (no-row) case, so the Razor switches on a UI type and never on the domain enum.
public enum SubscriptionViewState
{
    Free,
    Trialing,
    Active,
    PastDue,
    Suspended,
    Cancelled,
}

// Flat read projection: the state + the dates the body labels per state, and the card-on-file SAFE refs only.
// CardLast holds what LiqPay actually discloses — the trailing TWO digits of sender_card_mask2, not four
// (ReconcileBillingWebhookCommand.cs:218). There is no expiry: the callback never carries one and it is never
// guessed (:221), so the surface does not render one. Card refs are null when there is no active card on file
// (a no-card trial, or a revoked method).
public sealed record SubscriptionBillingView(
    SubscriptionViewState State,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? CurrentPeriodEndsAt,
    DateTimeOffset? CancelledAt,
    string? CardBrand,
    string? CardLast,
    // #4482 — true once ScheduleCancellation has been called but the finalize sweep hasn't run yet: State is
    // still Trialing/Active (full access), but the body must show "active until <date>", not the normal
    // renewal-date copy, per billing-subscription-ux.md's state table.
    bool CancelRequested,
    // #5364 — does the subject hold Pro RIGHT NOW (Subscription.GrantsPro, the same answer IProEntitlementQuery
    // gives every feature gate)? Carried explicitly because it is NOT derivable from State: every surface that
    // tried to derive it read `State != Free` — i.e. "a row exists" — and so told a Suspended, Cancelled or
    // trial-expired subject they were already subscribed while every gate treated them as free. Free is the
    // no-row case, so `State == Free` implies no entitlement, but the converse never held.
    bool GrantsPro,
    // #6084 — null until SetSignerIdentityCommand has been called at least once (Subscription.SignerIdentity
    // is nullable). Trailing, defaulted parameter so every pre-existing positional call site (fakes, tests)
    // predating this field keeps compiling unchanged.
    SignerIdentityView? SignerIdentity = null,
    // #11972 — a running trial may buy Pro now (Subscription.CanBuyDuringTrial); the paid period then
    // starts at TrialEndsAt. The plans page offers the periods and «Підписка» the key only when this is true.
    bool CanBuyDuringTrial = false,
    // #11972 (owner, 02.12) — any live Pro that may buy a period in advance (Subscription.CanExtend): a trial, with or without a
    // card, or a paid subscription. The paid-subscription surfaces read it (boards TariffExtend, TariffExtendBuy).
    bool CanExtend = false,
    // #12093 — the day Pro ends because the card on record can no longer be charged; null when it will not.
    DateTimeOffset? EndsForLackOfCardAt = null,
    // #7583 — the running grace of an unpaid case (Subscription.RunningGraceUntil), board TariffGrace.
    DateTimeOffset? GraceRunsUntil = null);

// Flat projection of Subscription.SignerIdentity (SigningIdentity) for the «Особа, що підписує» section —
// pre-fills the form so a second save is an edit, never a blind re-entry (#6084).
public sealed record SignerIdentityView(string FullName, SignerRole Role, string? TaxIdentifier);

// ADR-0014: every operation resolves its repositories from a FRESH IServiceScopeFactory child scope rather
// than constructor-injecting them, so the «Підписка» body never shares (and races on) the circuit-scoped
// PlatformDbContext with a sibling settings body or the shell's own gate query — the #2453 hazard.
public sealed class SubscriptionBillingClient : ISubscriptionBillingClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ISpaceOwnerGuard _owner;

    // #12756 — circuit-scoped, so taken here and not from the per-operation child scope.
    private readonly FlowOS.Web.Analytics.CheckoutConversionVisitor? _visitor;

    public SubscriptionBillingClient(IServiceScopeFactory scopeFactory, ISpaceOwnerGuard owner,
        FlowOS.Web.Analytics.CheckoutConversionVisitor? visitor = null)
    {
        _visitor = visitor;
        _scopeFactory = scopeFactory;
        _owner = owner;
    }

    // DEC-257 / #7435 — the tariff and the invoices are the OWNER's. Every STUDIO mutation asks here, on the server, before it reaches a handler; a
    // practitioner's own subscription has no owner/administrator split.
    private async Task<bool> IsRefusedAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
        => subject.Kind == SubscriptionSubjectKind.Studio
           && !await _owner.IsOwnerOfAsync(new TenantId(subject.Id), cancellationToken).ConfigureAwait(false);

    public Task<SubscriptionBillingView> GetForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => GetAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    public Task<SubscriptionBillingView> GetForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        => GetAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    public Task<SubscriptionPurchaseResult> StartPurchaseForTenantAsync(
        TenantId tenant, PlatformActorId buyer, BillingPeriod period, string? resultUrl,
        IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
        => StartPurchaseAsync(SubscriptionSubject.Studio(tenant), buyer, period, resultUrl, acceptedTermsShown, cancellationToken);

    public Task<SubscriptionPurchaseResult> StartPurchaseForPractitionerAsync(
        PlatformActorId actor, BillingPeriod period, string? resultUrl,
        IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
        => StartPurchaseAsync(SubscriptionSubject.Practitioner(actor), actor, period, resultUrl, acceptedTermsShown, cancellationToken);

    private async Task<SubscriptionPurchaseResult> StartPurchaseAsync(
        SubscriptionSubject subject, PlatformActorId buyer, BillingPeriod period, string? resultUrl,
        IReadOnlyList<AcceptedTermsEdition> acceptedTermsShown, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return SubscriptionPurchaseResult.Fail(SpaceAccessErrors.OwnerOnly);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<StartSubscriptionPurchaseHandler>();
        try
        {
            var checkout = await handler
                .HandleAsync(
                    new StartSubscriptionPurchaseCommand(subject, period, resultUrl, acceptedTermsShown, buyer, _visitor?.Value),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return SubscriptionPurchaseResult.Ok(checkout);
        }
        catch (InvalidOperationException ex)
        {
            return SubscriptionPurchaseResult.Fail(ex.Message);
        }
    }

    public async Task<string?> StartTrialForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(SubscriptionSubject.Studio(tenant), cancellationToken).ConfigureAwait(false))
            return SpaceAccessErrors.OwnerOnly;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var trials = scope.ServiceProvider.GetRequiredService<IProTrialGrantService>();
        return await trials.EnsureTrialAsync(tenant, cancellationToken).ConfigureAwait(false) ? null : DomainErrorCodes.Subscription.TrialUnavailable;
    }

    public async Task<string?> StartTrialForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var trials = scope.ServiceProvider.GetRequiredService<IProTrialGrantService>();
        return await trials.EnsureTrialAsync(actor, cancellationToken).ConfigureAwait(false) ? null : DomainErrorCodes.Subscription.TrialUnavailable;
    }

    public Task<SubscriptionCancellationResult> RequestCancellationForPractitionerAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => RequestCancellationAsync(SubscriptionSubject.Practitioner(actor), cancellationToken);

    public Task<SubscriptionCancellationResult> RequestCancellationForTenantAsync(TenantId tenant, CancellationToken cancellationToken)
        => RequestCancellationAsync(SubscriptionSubject.Studio(tenant), cancellationToken);

    public async Task<IReadOnlyList<AcceptedTermsEdition>> GetTermsInForceAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAcceptedTermsResolver>();
        var documents = await resolver.ResolveInForceAsync(cancellationToken).ConfigureAwait(false);
        return [.. documents.Select(d => new AcceptedTermsEdition(d.Kind, d.Version))];
    }

    private async Task<SubscriptionCancellationResult> RequestCancellationAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return new SubscriptionCancellationResult(false, SpaceAccessErrors.OwnerOnly);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<RequestSubscriptionCancellationHandler>();

        try
        {
            await handler.HandleAsync(new RequestSubscriptionCancellationCommand(subject), DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return new SubscriptionCancellationResult(true, null);
        }
        catch (InvalidOperationException ex)
        {
            return new SubscriptionCancellationResult(false, ex.Message);
        }
    }

    private async Task<SubscriptionBillingView> GetAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var subscriptions = scope.ServiceProvider.GetRequiredService<ISubscriptionRepository>();

        var subscription = await subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
            return new SubscriptionBillingView(SubscriptionViewState.Free, null, null, null, null, null, false, false, null);

        var (brand, last) = await ResolveCardAsync(scope, subscription.PaymentMethodId, cancellationToken).ConfigureAwait(false);

        var state = subscription.Status switch
        {
            SubscriptionStatus.Trialing => SubscriptionViewState.Trialing,
            SubscriptionStatus.Active => SubscriptionViewState.Active,
            SubscriptionStatus.PastDue => SubscriptionViewState.PastDue,
            SubscriptionStatus.Suspended => SubscriptionViewState.Suspended,
            SubscriptionStatus.Cancelled => SubscriptionViewState.Cancelled,
            // Fail loud on an unmapped status rather than silently showing a subscribed subject as Free:
            // SubscriptionStatus is append-only, so a value added later must force a mapping decision here,
            // not decay into the free plan. (Free is the no-row case above, never a subscription status.)
            _ => throw new InvalidOperationException($"platform.subscription.unmapped_status:{subscription.Status}"),
        };

        var now = DateTimeOffset.UtcNow;
        return new SubscriptionBillingView(
            state,
            subscription.TrialEndsAt,
            subscription.CurrentPeriodEndsAt,
            subscription.CancelledAt,
            brand,
            last,
            subscription.CancelRequested,
            subscription.GrantsPro(now),
            subscription.SignerIdentity is { } signer
                ? new SignerIdentityView(signer.FullName, signer.Role, signer.TaxIdentifier)
                : null,
            subscription.CanBuyDuringTrial(now),
            subscription.CanExtend(now),
            subscription.EndsForLackOfCardAt(cardChargeable: brand is not null, now),
            GraceRunsUntil: subscription.RunningGraceUntil(now));
    }

    public Task<SignerIdentityResult> SetSignerIdentityForPractitionerAsync(
        PlatformActorId actor, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
        => SetSignerIdentityAsync(SubscriptionSubject.Practitioner(actor), fullName, role, taxIdentifier, cancellationToken);

    public Task<SignerIdentityResult> SetSignerIdentityForTenantAsync(
        TenantId tenant, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
        => SetSignerIdentityAsync(SubscriptionSubject.Studio(tenant), fullName, role, taxIdentifier, cancellationToken);

    private async Task<SignerIdentityResult> SetSignerIdentityAsync(
        SubscriptionSubject subject, string fullName, SignerRole role, string? taxIdentifier, CancellationToken cancellationToken)
    {
        if (await IsRefusedAsync(subject, cancellationToken).ConfigureAwait(false))
            return new SignerIdentityResult(false, SpaceAccessErrors.OwnerOnly);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetSignerIdentityHandler>();

        try
        {
            await handler
                .HandleAsync(
                    new SetSignerIdentityCommand(subject, new SigningIdentity(fullName, role, taxIdentifier)),
                    DateTimeOffset.UtcNow, cancellationToken)
                .ConfigureAwait(false);
            return new SignerIdentityResult(true, null);
        }
        catch (InvalidOperationException ex)
        {
            return new SignerIdentityResult(false, ex.Message);
        }
    }

    // The card the subscription will actually charge is the one it points at (PaymentMethodId), not "some
    // method for this subject" — so a precise FindById, not a subject scan. Shown only while ACTIVE: a revoked
    // or token-erased method is no longer a chargeable card on file, so it reads as none.
    private static async Task<(string? Brand, string? Last)> ResolveCardAsync(
        AsyncServiceScope scope, BillingPaymentMethodId? paymentMethodId, CancellationToken cancellationToken)
    {
        if (paymentMethodId is not { } methodId)
            return (null, null);

        var methods = scope.ServiceProvider.GetRequiredService<IBillingPaymentMethodRepository>();
        var method = await methods.FindByIdAsync(methodId, cancellationToken).ConfigureAwait(false);
        if (method is null || method.Status != BillingPaymentMethodStatus.Active)
            return (null, null);

        return (method.Display.Brand, method.Display.Last4);
    }
}
