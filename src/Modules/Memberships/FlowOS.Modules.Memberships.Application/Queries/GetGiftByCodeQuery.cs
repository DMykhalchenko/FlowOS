// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// D52-X39c (#11551) — what `/gift/{Code}` shows. The code is the whole credential and is global, so the read takes no space; everything after it is scoped by the gift's own tenant.
/// <paramref name="Viewer"/> is whoever is signed in, or null.
/// </summary>
public sealed record GetGiftByCodeQuery(string Code, PlatformActorId? Viewer);

/// <summary>
/// A gift as the holder of its link reads it: the words on it and the terms that were paid for. No price and no payment, and nothing about who activated it beyond whether it was the viewer.
/// </summary>
/// <param name="State">The effective state: a gift past its date that the sweep has not stored yet already reads <see cref="GiftState.Expired"/>.</param>
/// <param name="Buyer">Whose name may head the page; the caller decides whether that name is presentable.</param>
public sealed record GiftByCodeDto(
    TenantId TenantId,
    GiftState State,
    string RecipientName,
    string? Wish,
    DateTimeOffset ValidUntil,
    PlatformActorId Buyer,
    bool ActivatedByViewer,
    DateTimeOffset? ActivatedAt,
    string PlanName,
    int VisitCount,
    bool IsUnlimited,
    int ValidityDays,
    int? FirstVisitStartWithinDays,
    PlanScope Scope);

public sealed class GetGiftByCodeQueryHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly TimeProvider _clock;

    public GetGiftByCodeQueryHandler(IMembershipGiftRepository gifts, IMembershipPurchaseRepository purchases, TimeProvider clock)
    {
        _gifts = gifts;
        _purchases = purchases;
        _clock = clock;
    }

    /// <summary>Null for a text that is not a code and for a code no gift has — the two read the same.</summary>
    public async Task<GiftByCodeDto?> HandleAsync(GetGiftByCodeQuery query, CancellationToken cancellationToken)
    {
        if (!GiftCode.TryParse(query.Code, out var code))
            return null;

        var gift = await _gifts.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (gift is null)
            return null;

        var purchase = await _purchases.FindAsync(new MembershipPurchaseId(gift.PurchaseId), gift.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("gift.invalid");

        return new GiftByCodeDto(
            gift.TenantId,
            gift.IsPastDate(_clock.GetUtcNow()) ? GiftState.Expired : gift.State,
            gift.RecipientName,
            gift.Wish,
            gift.ValidUntil,
            gift.Buyer,
            gift.State == GiftState.Activated && query.Viewer is { } viewer && gift.ActivatedBy == viewer,
            gift.ActivatedAt,
            purchase.PlanName,
            purchase.VisitCount,
            purchase.IsUnlimited,
            purchase.ValidityDays,
            purchase.FirstVisitStartWithinDays,
            purchase.Scope);
    }
}
