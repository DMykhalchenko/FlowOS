// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>D52-X39 (#11551) — what a gift purchase was asked with: the name the gift is made out to, the buyer's wish and how long the gift works.</summary>
public sealed record MembershipPurchaseGiftDto(string RecipientName, string? Wish, int ValidMonths)
{
    public static MembershipPurchaseGiftDto? From(MembershipPurchase p)
        => p is { IsGift: true, GiftRecipientName: { } name, GiftValidMonths: { } months } ? new(name, p.GiftWish, months) : null;
}
