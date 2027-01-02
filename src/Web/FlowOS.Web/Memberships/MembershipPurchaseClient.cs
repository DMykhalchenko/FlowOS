// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Account;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Web.Memberships;

public sealed class MembershipPurchaseClient : IMembershipPurchaseClient
{
    // ADR-0014 (#2454/#3152): one child scope per operation, never constructor-injected repositories or
    // handlers. A Blazor circuit shares one DbContext across every component on screen, and this page runs
    // several independent reads on load — precisely the shape that throws «A second operation was started
    // on this context instance» (#2453).
    private readonly IServiceScopeFactory _scopeFactory;
    // #12748 — a purchase is requested by a click, where the first and last touch can be read back.
    private readonly FlowOS.Web.PlatformServices.IAttributionReader? _attribution;

    public MembershipPurchaseClient(IServiceScopeFactory scopeFactory, FlowOS.Web.PlatformServices.IAttributionReader? attribution = null)
    {
        _attribution = attribution;
        _scopeFactory = scopeFactory;
    }

    public async Task<StorefrontPurchaseContext?> GetPurchaseContextAsync(
        string tenantSlug, Guid planId, PlatformActorId? viewer, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantSlug))
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenant = await sp.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);

        // Anything but Active is the public 404, one message. Distinguishing "no such studio" from "a studio
        // that is not there right now" would disclose that the tenant exists.
        if (tenant is null || tenant.Status != TenantStatus.Active)
            return null;

        // DEC-401 (#14011) — a withheld space is the same 404 for everybody but the review account it belongs to. The existence middleware
        // does not answer for this route, and the first-party API has no middleware of its own, so both doors are closed here.
        var withheld = sp.GetRequiredService<IWithheldTenants>();
        if (await withheld.IsWithheldAsync(tenant.Id, cancellationToken).ConfigureAwait(false)
            && !(viewer is { } person && await withheld.IsReviewAccountOfAsync(tenant.Id, person.Value, cancellationToken).ConfigureAwait(false)))
        {
            return null;
        }

        // The repository read, not GetMembershipPlansQuery: the query's ActiveOnly filter would hide a
        // withdrawn plan, and Withdrawn is a state this page must tell the visitor about by name.
        var plan = await sp.GetRequiredService<IMembershipPlanRepository>()
            .FindAsync(new MembershipPlanId(planId), tenant.Id, cancellationToken).ConfigureAwait(false);

        var payments = sp.GetRequiredService<FlowOS.Web.Payments.IPaymentProviderConnectionsClient>();
        // #7542 — «На місці» is offered unless the space takes only a card: the same prepay policy that
        // decides it for a class (BookingPayFlow.OnlineRequired). The payment itself is recorded at the
        // desk by the host (RecordOfflinePaymentCommand → MembershipOnPaymentAcceptedHandler).
        var acceptsOnSite = await payments.GetPaymentTimingPolicyAsync(tenant.Id.Value, cancellationToken).ConfigureAwait(false)
            != FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required;
        // D52-X66b (#12216) — where the buyer has the choice, the space's online-payment limit used up this month drops the card way.
        var onlineLimitReached = acceptsOnSite
            && await payments.IsOnlineLimitReachedAsync(FlowOS.Web.Payments.PaymentsSubject.Studio(tenant.Id.Value), cancellationToken).ConfigureAwait(false);

        return new StorefrontPurchaseContext(
            tenant.Id,
            tenant.Name,
            plan is null ? null : MembershipPlanDto.From(plan),
            tenant.IsBookingOpen(DateTimeOffset.UtcNow),
            tenant.BookingOpensAtUtc,
            acceptsOnSite,
            onlineLimitReached);
    }

    public async Task<Guid?> FindClientIdAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var client = await scope.ServiceProvider.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenantId, actorId, cancellationToken).ConfigureAwait(false);

        return client?.Id.Value;
    }

    public async Task<Guid> ResolveClientIdAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var command = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Booking.ILinkedClientCommandLookup>()
            .ForAsync(tenantId, actorId, ClientOrigin.Membership, cancellationToken).ConfigureAwait(false);
        var clientId = await scope.ServiceProvider.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(command, cancellationToken)
            .ConfigureAwait(false);

        return clientId.Value;
    }

    public async Task<MembershipDto?> GetUsableMembershipAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // StudioToday, not UtcNow.Date — validity is decided against the studio's calendar day, and UTC is
        // the wrong day for three hours every Kyiv evening (#3066).
        var studioToday = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);

        return await sp.GetRequiredService<GetUsableMembershipQueryHandler>().HandleAsync(
            new GetUsableMembershipQuery(tenantId, new MembershipClientId(clientId), studioToday, PlanScope.None),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<MembershipDto?> GetActiveMembershipAsync(
        TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var studioToday = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);

        var membership = await sp.GetRequiredService<GetActiveMembershipQueryHandler>().HandleAsync(
            new GetActiveMembershipQuery(tenantId, new MembershipId(membershipId), studioToday),
            cancellationToken).ConfigureAwait(false);

        return membership is null ? null : MembershipDto.From(membership);
    }

    public async Task<MembershipPurchaseDto?> GetLatestPurchaseForPlanAsync(
        TenantId tenantId, Guid clientId, Guid planId, bool gift, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetLatestMembershipPurchaseForPlanQueryHandler>()
            .HandleAsync(
                new GetLatestMembershipPurchaseForPlanQuery(
                    tenantId, new MembershipClientId(clientId), new MembershipPlanId(planId), gift),
                cancellationToken).ConfigureAwait(false);
    }

    public async Task<MembershipPurchaseDto?> GetPurchaseStateAsync(
        TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var state = await scope.ServiceProvider.GetRequiredService<GetMembershipPurchaseStateQueryHandler>()
            .HandleAsync(
                new GetMembershipPurchaseStateQuery(tenantId, new MembershipPurchaseId(purchaseId)),
                cancellationToken).ConfigureAwait(false);

        return state?.Purchase;
    }

    private async Task<(AttributionInfo? First, AttributionInfo? Last)> ReadTouchesAsync() =>
        _attribution is null ? default : (await _attribution.ReadFirstAsync(), await _attribution.ReadLastAsync());

    public async Task<MembershipPurchaseDto> RequestPurchaseAsync(
        TenantId tenantId, Guid clientId, Guid planId, CancellationToken cancellationToken)
    {
        var (first, last) = await ReadTouchesAsync().ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<RequestMembershipPurchaseHandler>()
            .HandleAsync(
                new RequestMembershipPurchaseCommand(
                    tenantId, new MembershipClientId(clientId), new MembershipPlanId(planId), Attribution: first, LastTouch: last),
                cancellationToken).ConfigureAwait(false);
    }

    public async Task<MembershipPurchaseDto> RequestGiftPurchaseAsync(
        TenantId tenantId, Guid clientId, Guid planId, MembershipGiftIntent gift, CancellationToken cancellationToken)
    {
        var (first, last) = await ReadTouchesAsync().ConfigureAwait(false);
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (!sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.MembershipsGift))
            throw new InvalidOperationException(DomainErrorCodes.Membership.PlanNotGiftable);

        return await sp.GetRequiredService<RequestMembershipPurchaseHandler>()
            .HandleAsync(
                new RequestMembershipPurchaseCommand(
                    tenantId, new MembershipClientId(clientId), new MembershipPlanId(planId), gift, first, last),
                cancellationToken).ConfigureAwait(false);
    }

    public async Task<BuyerGiftPurchase?> GetBuyerGiftPurchaseAsync(
        TenantId tenantId, Guid purchaseId, Guid planId, PlatformActorId buyer, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetBuyerGiftPurchaseQueryHandler>()
            .HandleAsync(
                new GetBuyerGiftPurchaseQuery(tenantId, new MembershipPurchaseId(purchaseId), new MembershipPlanId(planId), buyer),
                cancellationToken).ConfigureAwait(false);
    }

    public async Task<OnlineCheckoutResult?> ResumeCheckoutAsync(
        TenantId tenantId, string orderId, string callbackUrl, string returnUrl, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var existing = await sp.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>()
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenantId, orderId), cancellationToken).ConfigureAwait(false);

        return await CheckoutResumption.TryResumeAsync(sp, tenantId, orderId, existing, callbackUrl, returnUrl, cancellationToken).ConfigureAwait(false) switch
        {
            CheckoutResumption.Outcome.Resumed resumed => resumed.Checkout,
            CheckoutResumption.Outcome.StillLive => throw new InvalidOperationException(DomainErrorCodes.Payment.CheckoutStillOpen),
            _ => null,
        };
    }

    public async Task<OnlineCheckoutResult> StartCheckoutAsync(
        TenantId tenantId, PlatformActorId payer, string orderId, long amountKopecks, string description,
        string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken, bool isGift = false)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // #4638 — through the shared policy (IPaymentPayerResolver), not a raw actor id: this must agree
        // with whatever OrderOnMembershipPurchaseRequestedHandler resolved for the same person, or the
        // order and its settlement would be filed under two different identity spaces.
        var payerClientId = await sp.GetRequiredService<FlowOS.Web.Payments.IPaymentPayerResolver>()
            .ResolveFromActorAsync(tenantId, payer, cancellationToken).ConfigureAwait(false);

        // #5389 — the paying client's own name, so PaymentDetail's hero shows who bought the membership
        // instead of the generic ClientFallback label. Same lookup EventDetailClient's booking checkout
        // uses; a client with no CRM row yet (should not happen — ResolveClientIdAsync already minted one
        // via #3735) leaves this null, which Payment.Create already treats as "no name known".
        var client = await sp.GetRequiredService<IClientRepository>()
            .FindByLinkedActorAsync(tenantId, payer, cancellationToken).ConfigureAwait(false);
        var clientDisplayName = client is null ? null : $"{client.FirstName} {client.LastName}".Trim();

        // D52-X66b (#12216) — the same read as AcceptsOnSite above: a space that takes only a card leaves the buyer no on-site way, so the payment is
        // not refused at the online limit. A gift is paid only by card (board BuyPlanGift), so its payer has no on-site way either.
        var onSiteAlternative = !isGift && await sp.GetRequiredService<FlowOS.Web.Payments.IPaymentProviderConnectionsClient>()
            .GetPaymentTimingPolicyAsync(tenantId.Value, cancellationToken).ConfigureAwait(false)
            != FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required;

        return await sp.GetRequiredService<GenerateOnlineCheckoutHandler>()
            .HandleAsync(
                new GenerateOnlineCheckoutCommand(
                    // #4544 — a membership is the studio's own sale (see OrderOnMembershipPurchaseRequestedHandler);
                    // its order is provisioned with the same payee, so this agrees with it rather than racing it.
                    tenantId, ConnectionOwner.Studio(tenantId), payerClientId, orderId, amountKopecks, description,
                    LiqPayCallbackUrl: callbackUrl, MonobankWebHookUrl: monobankWebHookUrl, ReturnUrl: returnUrl,
                    ClientDisplayName: clientDisplayName, OnSiteAlternative: onSiteAlternative),
                cancellationToken).ConfigureAwait(false);
    }
}
