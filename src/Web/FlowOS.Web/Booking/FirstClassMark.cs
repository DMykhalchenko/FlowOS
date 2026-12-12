// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

/// <summary>
/// #12660 — the first-class mark of a listing row, one rule for every listing (the catalogue, the studio classes page): the figure the booking page offers.
/// The class's own offer (Free, Percent n; #7424) decides first, at the price the booking charges; only a class that offers nothing falls back to the studio's
/// policy — the order <see cref="TrialEligibilityLookup"/> follows. Null: no mark.
/// </summary>
internal static class FirstClassMark
{
    // #11986 / #12055 — only on an ordinary class that costs something and has a discipline (the lookup offers no trial elsewhere), never above the class price.
    public static long? Kopecks(string eventType, long? priceKopecks, string? discipline, string ownOfferKind, byte ownOfferPercent, TrialClassPolicyResult? studioPolicy)
    {
        if (!TrialEligibilityLookup.IsRegularClass(eventType) || priceKopecks is not { } price || price <= 0 || string.IsNullOrEmpty(discipline))
            return null;

        if (Enum.TryParse<TrialOfferKind>(ownOfferKind, out var kind) && kind != TrialOfferKind.None)
            return kind == TrialOfferKind.Free ? 0 : TrialOffer.OfPercent(ownOfferPercent).PriceFor(price);

        return studioPolicy is { Enabled: true }
            ? (studioPolicy.DiscountedPriceKopecks is { } discounted && discounted > 0 ? Math.Min(discounted, price) : 0)
            : null;
    }
}
