// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Web.Errors;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Memberships;

// #14003 — the offer of a plan for a caller that is not a page (the first-party API). It asks what /s/{slug}/buy/{plan} asks, through the same client, so both say the same;
// each call opens its own scope (ADR-0014). Money by card never passes here: the site's page opens and resumes the checkout.
internal sealed class PlanOfferClient(
    IMembershipPurchaseClient purchases, IErrorPageIdentityClient people, IReleaseFlagGate flags, IServiceScopeFactory scopes) : IPlanOfferClient
{
    public async Task<PlanOfferDto?> GetAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken)
    {
        if (await purchases.GetPurchaseContextAsync(space, planId, actor, cancellationToken).ConfigureAwait(false) is not { Plan: { } plan } context)
            return null;

        var buyer = await people.GetAsync(actor.Value, cancellationToken).ConfigureAwait(false);
        // Read only: a card of a client is not made for someone who only looks.
        var client = await purchases.FindClientIdAsync(context.TenantId, actor, cancellationToken).ConfigureAwait(false);
        var usable = client is { } holder ? await purchases.GetUsableMembershipAsync(context.TenantId, holder, cancellationToken).ConfigureAwait(false) : null;

        return new PlanOfferDto(
            context.StudioName,
            flags.IsEnabled(ReleaseFlags.MembershipsPlanTerms) ? plan : plan with { TermsText = null },
            context.IsBookingOpen,
            context.IsBookingOpen ? null : context.BookingOpensAtUtc,
            context.AcceptsOnSite,
            AcceptsCard: !(context.AcceptsOnSite && context.OnlineLimitReached),
            IsGiftable: flags.IsEnabled(ReleaseFlags.MembershipsGift) && plan is { IsActive: true, GiftValidMonths: not null },
            buyer?.DisplayName, buyer?.PhoneMasked, usable?.ValidUntil,
            client is { } payer ? await AttemptAsync(context.TenantId, payer, planId, cancellationToken).ConfigureAwait(false) : null);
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

    private async Task<PlanAttemptDto?> AttemptAsync(TenantId tenant, Guid client, Guid planId, CancellationToken cancellationToken)
    {
        // A gift is never this person's membership; its buyer reads it on the site.
        if (await purchases.GetLatestPurchaseForPlanAsync(tenant, client, planId, cancellationToken).ConfigureAwait(false) is not { Gift: null } latest)
            return null;

        var membership = latest is { Status: nameof(MembershipPurchaseStatus.Completed), MembershipId: { } id }
            ? await purchases.GetActiveMembershipAsync(tenant, id, cancellationToken).ConfigureAwait(false)
            : null;
        IReadOnlyList<Payment> tried = latest.Status == nameof(MembershipPurchaseStatus.Requested)
            ? await PaymentsOfAsync(tenant, latest.Id, cancellationToken).ConfigureAwait(false)
            : [];
        // #14012 — the bank refused the card, or the payment was left to expire: nothing of this purchase goes on, so the plan is offered anew, as the site's page does.
        if (tried.Count > 0 && tried.All(p => p.Status is PaymentStatus.Failed or PaymentStatus.Expired))
            return null;

        return new PlanAttemptDto(latest, CardBegun: tried.Any(p => p.Status == PaymentStatus.Pending), membership?.ValidUntil);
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
