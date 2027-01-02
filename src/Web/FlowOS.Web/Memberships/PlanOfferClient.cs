// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Errors;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Memberships;

// #14003 — the offer of a plan for a caller that is not a page (the first-party API). It asks what /s/{slug}/buy/{plan} asks, through the same client, so both say the same;
// each call opens its own scope (ADR-0014). A plan's card is taken on the provider's own page (#14114). A gift's payment (#14033) is opened with the purchase and continued on the site's page, which finds the words already typed.
internal sealed class PlanOfferClient(
    IMembershipPurchaseClient purchases, IErrorPageIdentityClient people, IReleaseFlagGate flags, IServiceScopeFactory scopes,
    IHttpContextAccessor http, IPublicOrigin origin, IStringLocalizer<PublicResource> words) : IPlanOfferClient
{
    public async Task<PlanOfferDto?> GetAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken)
    {
        if (await purchases.GetPurchaseContextAsync(space, planId, actor, cancellationToken).ConfigureAwait(false) is not { Plan: { } plan } context)
            return null;

        var buyer = await people.GetAsync(actor.Value, cancellationToken).ConfigureAwait(false);
        // Read only: a card of a client is not made for someone who only looks.
        var client = await purchases.FindClientIdAsync(context.TenantId, actor, cancellationToken).ConfigureAwait(false);
        var usable = client is { } holder ? await purchases.GetUsableMembershipAsync(context.TenantId, holder, cancellationToken).ConfigureAwait(false) : null;

        // #14120 — read apart: one «newest» answer for both let a newer gift hide the person's own purchase, and the other way round.
        var own = client is { } payer ? await purchases.GetLatestPurchaseForPlanAsync(context.TenantId, payer, planId, gift: false, cancellationToken).ConfigureAwait(false) : null;
        var given = client is { } card ? await purchases.GetLatestPurchaseForPlanAsync(context.TenantId, card, planId, gift: true, cancellationToken).ConfigureAwait(false) : null;

        return new PlanOfferDto(
            context.StudioName,
            flags.IsEnabled(ReleaseFlags.MembershipsPlanTerms) ? plan : plan with { TermsText = null },
            context.IsBookingOpen,
            context.IsBookingOpen ? null : context.BookingOpensAtUtc,
            context.AcceptsOnSite,
            AcceptsCard: !(context.AcceptsOnSite && context.OnlineLimitReached),
            IsGiftable: flags.IsEnabled(ReleaseFlags.MembershipsGift) && plan is { IsActive: true, GiftValidMonths: not null },
            buyer?.DisplayName, buyer?.PhoneMasked, usable?.ValidUntil,
            own is null ? null : await AttemptAsync(context.TenantId, own, cancellationToken).ConfigureAwait(false),
            given is null ? null : await UnfinishedGiftAsync(context.TenantId, given, cancellationToken).ConfigureAwait(false));
    }

    public async Task<PlanOfferDto?> BuyAtTheSpaceAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken)
    {
        if (await GetAsync(actor, space, planId, cancellationToken).ConfigureAwait(false) is not { } offer)
            return null;
        if (offer.Attempt is { Purchase.Status: nameof(MembershipPurchaseStatus.Requested) })
            return offer;
        if (!offer.IsOpen || !offer.AcceptsAtTheSpace)
            throw new InvalidOperationException(DomainErrorCodes.Membership.PlanNotAvailable);

        if (await purchases.GetPurchaseContextAsync(space, planId, actor, cancellationToken).ConfigureAwait(false) is not { } context)
            return null;

        var client = await purchases.ResolveClientIdAsync(context.TenantId, actor, cancellationToken).ConfigureAwait(false);
        var bought = await purchases.RequestPurchaseAsync(context.TenantId, client, planId, cancellationToken).ConfigureAwait(false);
        return offer with { Attempt = new PlanAttemptDto(bought, CardBegun: false, ValidUntilUtc: null) };
    }

    // The order of the site's page: what was begun is continued, and only when nothing goes on is a payment opened.
    public async Task<PlanCheckoutDto?> PayByCardAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken)
    {
        if (await GetAsync(actor, space, planId, cancellationToken).ConfigureAwait(false) is not { } offer)
            return null;
        if (offer.Attempt is { Purchase.Status: nameof(MembershipPurchaseStatus.Requested), Paid: true })
            return new PlanCheckoutDto(PayUrl: null);
        if (!offer.Plan.IsActive || !offer.IsOpen || !offer.AcceptsCard)
            throw new InvalidOperationException(DomainErrorCodes.Membership.PlanNotAvailable);
        if (await purchases.GetPurchaseContextAsync(space, planId, actor, cancellationToken).ConfigureAwait(false) is not { } context)
            return null;

        var site = Site();
        var callback = $"{site}/payments/callback?tenantId={context.TenantId.Value}";
        string ReturnTo(Guid purchase) => $"{site}/s/{space}/buy/{planId}?purchase={purchase}";

        if (offer.Attempt is { CardBegun: true, Purchase: { } begun }
            && await purchases.ResumeCheckoutAsync(context.TenantId, MembershipPurchaseOrderId.For(begun.Id), callback, ReturnTo(begun.Id), cancellationToken).ConfigureAwait(false) is { } resumed)
        {
            return AddressOf(resumed);
        }

        var client = await purchases.ResolveClientIdAsync(context.TenantId, actor, cancellationToken).ConfigureAwait(false);
        var bought = await purchases.RequestPurchaseAsync(context.TenantId, client, planId, cancellationToken).ConfigureAwait(false);
        return AddressOf(await purchases.StartCheckoutAsync(
            context.TenantId, actor, MembershipPurchaseOrderId.For(bought.Id), bought.PriceKopecks, bought.PlanName,
            callback, monobankWebHookUrl: $"{site}/payments/mono/callback", ReturnTo(bought.Id), cancellationToken).ConfigureAwait(false));
    }

    private static PlanCheckoutDto AddressOf(OnlineCheckoutResult checkout) =>
        new(SelfServiceBookingCheckout.ToUrl(checkout) ?? throw new InvalidOperationException($"The checkout of payment {checkout.PaymentId} has no address."));

    public async Task<PlanGiftDto?> BuyAsGiftAsync(PlatformActorId actor, string space, Guid planId, string recipientName, string? wish, CancellationToken cancellationToken)
    {
        if (await GetAsync(actor, space, planId, cancellationToken).ConfigureAwait(false) is not { } offer)
            return null;
        if (!offer.IsGiftable)
            throw new InvalidOperationException(DomainErrorCodes.Membership.PlanNotGiftable);
        if (offer.Gift is { } unfinished)
            return unfinished;
        if (!offer.IsOpen)
            throw new InvalidOperationException(DomainErrorCodes.Membership.PlanNotAvailable);

        if (await purchases.GetPurchaseContextAsync(space, planId, actor, cancellationToken).ConfigureAwait(false) is not { } context)
            return null;

        var client = await purchases.ResolveClientIdAsync(context.TenantId, actor, cancellationToken).ConfigureAwait(false);
        var bought = await purchases.RequestGiftPurchaseAsync(
            context.TenantId, client, planId, new MembershipGiftIntent(actor, recipientName, wish), cancellationToken).ConfigureAwait(false);

        var site = Site();
        await purchases.StartCheckoutAsync(
            context.TenantId, actor, MembershipPurchaseOrderId.For(bought.Id), bought.PriceKopecks, PlanPurchaseText.GiftReceipt(bought.PlanName, words),
            callbackUrl: $"{site}/payments/callback?tenantId={context.TenantId.Value}",
            monobankWebHookUrl: $"{site}/payments/mono/callback",
            returnUrl: $"{site}/s/{space}/buy/{planId}?purchase={bought.Id}",
            cancellationToken, isGift: true).ConfigureAwait(false);

        return new PlanGiftDto(bought, CardBegun: true, Code: null, ValidUntilUtc: null);
    }

    public async Task<PlanGiftDto?> GetGiftAsync(PlatformActorId actor, string space, Guid planId, Guid purchaseId, CancellationToken cancellationToken)
    {
        if (await purchases.GetPurchaseContextAsync(space, planId, actor, cancellationToken).ConfigureAwait(false) is not { } context
            || await purchases.GetBuyerGiftPurchaseAsync(context.TenantId, purchaseId, planId, actor, cancellationToken).ConfigureAwait(false) is not { } mine)
        {
            return null;
        }

        var ready = mine.Gift is { CanBeActivated: true } gift ? gift : null;
        return await UnfinishedGiftAsync(context.TenantId, mine.Purchase, cancellationToken).ConfigureAwait(false)
            ?? new PlanGiftDto(mine.Purchase, CardBegun: false, ready?.Code, ready?.ValidUntil);
    }

    private string Site()
    {
        var request = http.HttpContext?.Request ?? throw new InvalidOperationException("A gift is bought within a request.");
        return origin.Origin($"{request.Scheme}://{request.Host}/").TrimEnd('/');
    }

    // A paid purchase stays Requested until the outbox completes it, so a settled payment goes on as a pending one does.
    private async Task<PlanGiftDto?> UnfinishedGiftAsync(TenantId tenant, MembershipPurchaseDto purchase, CancellationToken cancellationToken)
    {
        if (purchase.Status != nameof(MembershipPurchaseStatus.Requested))
            return null;

        var goingOn = (await PaymentsOfAsync(tenant, purchase.Id, cancellationToken).ConfigureAwait(false)).Where(p => !Refused(p)).ToList();
        return goingOn.Count == 0
            ? null
            : new PlanGiftDto(purchase, CardBegun: true, Code: null, ValidUntilUtc: null, Paid: goingOn.Any(Settled));
    }

    private static bool Refused(Payment payment) => payment.Status is PaymentStatus.Failed or PaymentStatus.Expired;

    private static bool Settled(Payment payment) => payment.Status != PaymentStatus.Pending && !Refused(payment);

    private async Task<PlanAttemptDto?> AttemptAsync(TenantId tenant, MembershipPurchaseDto latest, CancellationToken cancellationToken)
    {
        var membership = latest is { Status: nameof(MembershipPurchaseStatus.Completed), MembershipId: { } id }
            ? await purchases.GetActiveMembershipAsync(tenant, id, cancellationToken).ConfigureAwait(false)
            : null;
        IReadOnlyList<Payment> tried = latest.Status == nameof(MembershipPurchaseStatus.Requested)
            ? await PaymentsOfAsync(tenant, latest.Id, cancellationToken).ConfigureAwait(false)
            : [];
        // #14012 — the bank refused the card, or the payment was left to expire: nothing of this purchase goes on, so the plan is offered anew, as the site's page does.
        if (tried.Count > 0 && tried.All(Refused))
            return null;

        return new PlanAttemptDto(latest, CardBegun: tried.Any(p => !Refused(p)), membership?.ValidUntil, Paid: tried.Any(Settled));
    }

    // A checkout leaves a pending payment under the order of the purchase, whichever provider opened it; a purchase to be paid at the space has an order and no payment.
    private async Task<IReadOnlyList<Payment>> PaymentsOfAsync(TenantId tenant, Guid purchase, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
            .FindBySubjectRefAsync(tenant, MembershipPurchaseOrderId.For(purchase), cancellationToken).ConfigureAwait(false);
        if (order is null)
            return [];

        return await scope.ServiceProvider.GetRequiredService<IPaymentRepository>().GetByOrderAsync(order.Id, tenant, cancellationToken).ConfigureAwait(false);
    }
}
