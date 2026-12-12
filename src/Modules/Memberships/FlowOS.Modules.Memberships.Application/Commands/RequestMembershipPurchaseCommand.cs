// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

/// <summary>
/// Opens a purchase attempt against a sellable plan (owner ruling on #3642: a separate
/// <see cref="MembershipPurchase"/> aggregate, not an extension of <see cref="Membership"/> itself).
///
/// <para>Deliberately does NOT check for an existing active membership before requesting — stacking is
/// allowed by the same ruling: an online purchase never refuses because the client already holds an active
/// membership at this studio.</para>
/// </summary>
public sealed record RequestMembershipPurchaseCommand(TenantId TenantId, MembershipClientId ClientId, MembershipPlanId PlanId, MembershipGiftIntent? Gift = null, AttributionInfo? Attribution = null, AttributionInfo? LastTouch = null);

/// <summary>D52-X39 (#11551) — the purchase is a gift: who pays, the name the gift is made out to and the buyer's wish.</summary>
public sealed record MembershipGiftIntent(PlatformActorId Buyer, string RecipientName, string? Wish);

public sealed class RequestMembershipPurchaseHandler
{
    private readonly IMembershipPlanRepository _plans;
    private readonly IMembershipPurchaseRepository _purchases;

    public RequestMembershipPurchaseHandler(IMembershipPlanRepository plans, IMembershipPurchaseRepository purchases)
    {
        _plans = plans;
        _purchases = purchases;
    }

    public async Task<MembershipPurchaseDto> HandleAsync(RequestMembershipPurchaseCommand command, CancellationToken cancellationToken)
    {
        // Tenant-scoped lookup: a PlanId belonging to another tenant resolves to nothing here, so a crafted
        // cross-tenant id is refused the same way as a plan that never existed — the caller cannot tell
        // "wrong tenant" from "no such plan", which is the point.
        var plan = await _plans.FindAsync(command.PlanId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.plan_not_found");

        // The inactive-plan check is NOT duplicated here (review on #3815): MembershipPurchase.Request is
        // the only place that decides it, throwing "membership.plan_not_available". A handler-level check
        // ahead of it — even for the same condition — makes that branch unreachable while the aggregate's
        // own unit test keeps asserting it, and #3741 would map a translation onto a key the command never
        // actually throws.
        var now = DateTimeOffset.UtcNow;
        var purchase = command.Gift is { } gift
            ? MembershipPurchase.RequestGift(plan, command.ClientId, gift.Buyer, gift.RecipientName, gift.Wish, now)
            : MembershipPurchase.Request(plan, command.ClientId, now);
        purchase.RecordTouches(command.Attribution, command.LastTouch);
        await _purchases.AddAsync(purchase, cancellationToken).ConfigureAwait(false);
        await _purchases.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return MembershipPurchaseDto.From(purchase);
    }
}
