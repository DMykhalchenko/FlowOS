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
