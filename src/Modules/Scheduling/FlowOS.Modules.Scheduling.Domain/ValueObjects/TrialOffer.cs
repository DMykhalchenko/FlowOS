// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-250 D21-P2/K2 — the first-lesson offer on a slot: None, Free, or Percent(n). The trial price is the
// slot price × (1 − n%), charged fresh at booking by Payments (#7424) — this value is read off the slot,
// never carried on an event. Opaque `(Kind, byte Percent)`, mirroring SlotOwner's style: the factories make
// an invalid value unconstructible, and `Create` re-guards the EF-rehydration path so a malformed stored row
// is refused rather than trusted. `byte` bounds Percent to 0–255; the factory tightens it to 1–99.
//
// Coexists with a studio's absolute `TenantTrialPolicy.DiscountedPriceKopecks` (DEC-250 K2 — that "stays for
// the studio"): the two are read on different paths and are deliberately not unified here. Which wins when
// both are present is the charge-time question #7424 resolves.
public readonly record struct TrialOffer(TrialOfferKind Kind, byte Percent)
{
    public static readonly TrialOffer None = new(TrialOfferKind.None, 0);

    public static readonly TrialOffer Free = new(TrialOfferKind.Free, 0);

    public static TrialOffer OfPercent(byte percent)
    {
        if (percent is < 1 or > 99)
            throw new InvalidOperationException("schedule.trial_percent_out_of_range");

        return new TrialOffer(TrialOfferKind.Percent, percent);
    }

    // #7424 — what the first class costs under this offer: Free is 0, Percent(n) is the full price × (1 − n%) rounded to the kopeck
    // (half away from zero, so 0.5 kopeck goes to the studio, never below zero). None is not an offer and has no trial price.
    public long PriceFor(long fullPriceKopecks)
    {
        if (fullPriceKopecks < 0)
            throw new InvalidOperationException("schedule.trial_price_negative");

        return Kind switch
        {
            TrialOfferKind.Free => 0,
            TrialOfferKind.Percent => (long)Math.Round(fullPriceKopecks * (100m - Percent) / 100m, MidpointRounding.AwayFromZero),
            _ => throw new InvalidOperationException("schedule.trial_offer_none_has_no_price"),
        };
    }

    // Guards a value assembled from storage (EF rehydration) or hand-built: Percent must carry 1–99, and
    // None/Free must carry no number. The aggregate calls this before accepting terms, so a malformed row
    // is a typed refusal rather than a silently wrong price.
    public void EnsureValid()
    {
        // A cast/rehydrated value could carry a Kind outside the defined set; a bare switch would let it
        // through (no case matches), and `.HasConversion<string>()` would store the bogus number as text.
        if (!Enum.IsDefined(Kind))
            throw new InvalidOperationException("schedule.trial_offer_malformed");

        switch (Kind)
        {
            case TrialOfferKind.Percent when Percent is < 1 or > 99:
                throw new InvalidOperationException("schedule.trial_percent_out_of_range");
            case TrialOfferKind.None or TrialOfferKind.Free when Percent != 0:
                throw new InvalidOperationException("schedule.trial_offer_malformed");
        }
    }
}
