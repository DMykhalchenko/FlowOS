// SPDX-License-Identifier: Apache-2.0
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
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
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

/// <summary>
/// #3741 — everything `/s/{Slug}/buy/{PlanId}` needs to read or do, behind one Web-layer client.
///
/// <para>Assembled HERE and not in a module because the page needs Platform (the studio's name and its
/// launch gate), Memberships (the plan, the purchase, the client's existing membership), CRM (the payer's
/// identity) and Payments (the checkout) in one view, and those must not meet at the database level —
/// the same rule <see cref="StudioPublicHomeClient"/> and <c>PublicScheduleClient</c> obey (#1904).</para>
/// </summary>
/// <remarks>
/// <para><b>The gate is read here, not on the page, and it refuses server-side.</b> A shared link, a
/// bookmark and a cached front door all reach this route directly, so the tenant's
/// <see cref="Tenant.IsBookingOpen"/> is asked on the way in — the same posture
/// <c>PublicScheduleClient.GetSlotDetailAsync</c> already takes for a gated booking. Its reason on this
/// route is not symmetry with the schedule: a membership's validity window is anchored to the day the
/// client PAID, so a 30-day pass sold two weeks before the space opens is a 16-day pass and nobody told
/// the buyer.</para>
/// <para><b>What this client deliberately does NOT read: the studio's payment connection.</b> The front
/// door shows «Придбати» whatever the provider state is, and the refusal happens when the client taps —
/// ask the domain, let it refuse. Pre-hiding the key would put the rule in one screen instead of on every
/// entry point, and cost the front door a payment-config read it does not otherwise need.</para>
/// </remarks>
public sealed record StorefrontPurchaseContext(
    TenantId TenantId,
    string StudioName,
    MembershipPlanDto? Plan,
    bool IsBookingOpen,
    DateTimeOffset? BookingOpensAtUtc,
    bool AcceptsOnSite = false,
    bool OnlineLimitReached = false);

public interface IMembershipPurchaseClient
{
    /// <summary>
    /// The studio, its gate, and the plan named by the route — or <c>null</c> when the SLUG resolves to
    /// nothing a visitor is owed a page for (no such studio, suspended, deactivated, or withheld by DEC-401 from
    /// everybody but the review account it belongs to, which is why <paramref name="viewer"/> is asked for).
    /// </summary>
    /// <remarks>
    /// Two different nulls, and the page renders the same message for both: a null return (no such studio)
    /// and a null <see cref="StorefrontPurchaseContext.Plan"/> (no such plan for this studio). That is not
    /// laziness — <c>PublicSurfaceExistenceMiddleware</c> does NOT police this route (its 404 matches only
    /// `/s/{slug}` and `/s/{slug}/classes`; the conversion routes are answered by Blazor, exactly as its own
    /// comment says of `/s/{slug}/book/{slotId}`), so an unresolvable slug arrives here and must be answered
    /// here. The plan is read with <c>ActiveOnly: false</c> equivalence — the repository returns it whatever
    /// its state — because "no such plan" and "withdrawn" are DIFFERENT states with different copy, and a
    /// read that filtered by <c>IsActive</c> would collapse the second into the first.
    /// </remarks>
    Task<StorefrontPurchaseContext?> GetPurchaseContextAsync(
        string tenantSlug, Guid planId, PlatformActorId? viewer, CancellationToken cancellationToken);

    /// <summary>The tenant's own CRM client for this actor, or null — read only, never minted (#11595).</summary>
    Task<Guid?> FindClientIdAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>The tenant's own CRM client for this actor, minted if absent (DEC-032).</summary>
    Task<Guid> ResolveClientIdAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>
    /// The membership this client could draw on today, if any — the source of the quiet «У вас вже є
    /// активний абонемент до …» line. Asked of the module (<c>GetUsableMembershipQuery</c>) rather than
    /// filtered here: an unlimited membership carries <c>RemainingVisits = 0</c> by construction, so the
    /// obvious Web-layer predicate drops every one of them (#3096).
    /// </summary>
    Task<MembershipDto?> GetUsableMembershipAsync(
        TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    /// <summary>
    /// The membership a completed purchase produced, if it is active today — the source of the acquired
    /// card's «діє до …» date.
    /// </summary>
    /// <remarks>
    /// Read from the MEMBERSHIP rather than recomputed from the purchase snapshot, because the snapshot does
    /// not carry the day the money landed: <c>MembershipGrantOnSettlementHandler</c> anchors the window to
    /// the SETTLEMENT event's studio-local day, so any date this page derived itself would be a second
    /// opinion that can disagree with the one the client actually holds. Asked through
    /// <c>GetActiveMembershipQuery</c>, whose own validity gate matches the claim the copy makes — a null
    /// means «Абонемент активний» would be false, and the page says less instead of saying that.
    /// </remarks>
    Task<MembershipDto?> GetActiveMembershipAsync(
        TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>
    /// This client's newest attempt at this plan — the input resume-on-reload has no other way to get.
    /// <paramref name="gift"/> asks for what they began as a gift instead of their own (#14120).
    /// </summary>
    Task<MembershipPurchaseDto?> GetLatestPurchaseForPlanAsync(
        TenantId tenantId, Guid clientId, Guid planId, bool gift, CancellationToken cancellationToken);

    /// <summary>
    /// One purchase by id, for the return-URL reading. <c>null</c> when it does not resolve for this tenant.
    /// </summary>
    /// <remarks>
    /// Returns the DTO rather than <c>MembershipPurchaseState</c> on purpose: that wrapper's
    /// <c>IsResolved</c> is <c>Status != Requested</c>, so it answers "has this attempt FINISHED", not "did
    /// it succeed" — and a caller reading it as success shows a CANCELLED purchase as a bought membership.
    /// Handing back the status itself leaves the page no such shortcut to take.
    /// </remarks>
    Task<MembershipPurchaseDto?> GetPurchaseStateAsync(
        TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken);

    /// <summary>
    /// Opens the purchase, freezing the plan's terms into a snapshot.
    /// Throws <c>membership.plan_not_found</c> (no such plan for this tenant) or
    /// <c>membership.plan_not_available</c> (it exists and is withdrawn) — the page maps both.
    /// </summary>
    Task<MembershipPurchaseDto> RequestPurchaseAsync(
        TenantId tenantId, Guid clientId, Guid planId, CancellationToken cancellationToken);

    /// <summary>
    /// D52-X39 (#11551) — opens a purchase of the plan as a gift: the payer gets no membership, a gift is issued when the money lands. Refused with
    /// <c>membership.plan_not_giftable</c> for a plan not sold as a gift and while <c>Release.Memberships.Gift</c> is off, which hides only the sale.
    /// </summary>
    Task<MembershipPurchaseDto> RequestGiftPurchaseAsync(
        TenantId tenantId, Guid clientId, Guid planId, MembershipGiftIntent gift, CancellationToken cancellationToken);

    /// <summary>
    /// The buyer's own gift purchase of this plan, with the gift once it is issued; <c>null</c> for anyone but its buyer, another plan or no gift.
    /// Not gated by the release flag: money already paid is always shown.
    /// </summary>
    Task<BuyerGiftPurchase?> GetBuyerGiftPurchaseAsync(
        TenantId tenantId, Guid purchaseId, Guid planId, PlatformActorId buyer, CancellationToken cancellationToken);

    /// <summary>
    /// The checkout this purchase ALREADY has, re-derived from the order correlated by
    /// <c>MembershipPurchaseOrderId</c>; <c>null</c> when there is nothing to resume.
    /// </summary>
    /// <remarks>
    /// It resumes, it never re-charges. An order's provider-facing reference is unique per tenant
    /// (ADR-0017), so opening a FRESH checkout for an attempt that already has one is either refused
    /// (<c>payment.order_id_exists</c>) or, with that guard relaxed, a double-charge generator wearing a
    /// bug fix. Throws for a demo tenant's placeholder credential — a null gives the page nothing it can
    /// say out loud — and <c>payment.checkout_still_open</c> for a monobank attempt that is alive at the bank but
    /// left no page to hand back.
    /// </remarks>
    Task<OnlineCheckoutResult?> ResumeCheckoutAsync(
        TenantId tenantId, string orderId, string callbackUrl, string returnUrl, CancellationToken cancellationToken);

    /// <summary>
    /// The first checkout for a freshly requested purchase, against whichever online provider the studio
    /// actually has Connected (#5047) — never assumed to be LiqPay.
    /// </summary>
    Task<OnlineCheckoutResult> StartCheckoutAsync(
        TenantId tenantId, PlatformActorId payer, string orderId, long amountKopecks, string description,
        string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken, bool isGift = false);
}
