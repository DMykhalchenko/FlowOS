// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-250 — a slot-level record: the payment Timing (Prepay | OnSite) and the trial offer (its kind plus,
// for Percent, the number 1–99). Stored on every slot (never null): `Default` is OnSite + None, the behaviour
// of every slot before this field, which the migration backfills. A studio slot's Timing is a harmless unread
// default (the studio's PaymentTimingPolicy governs there, DEC-250 K3); the trial offer is always
// authoritative (K2). Locked after the first booking (ScheduleSlot.SetPaymentTerms) and copied unchanged onto
// every occurrence of a series.
//
// The trial is held as two SCALARS (kind + percent) rather than a nested TrialOffer value, because EF Core
// cannot bind a complex-typed constructor parameter when mapping this as a ComplexProperty — the leaves must
// be scalars. `Trial()` rebuilds the TrialOffer VO for callers that want it; it is a method, not a property,
// so EF never tries to map it. Not carried in any domain event: Payments/Booking read it fresh off the slot
// (the same discipline PriceKopecks follows), so the outbox ordinal rule never reaches it.
public readonly record struct PaymentTerms(PaymentTiming Timing, TrialOfferKind TrialKind, byte TrialPercent)
{
    public static readonly PaymentTerms Default = new(PaymentTiming.OnSite, TrialOfferKind.None, 0);

    public static PaymentTerms Create(PaymentTiming timing, TrialOffer trial)
    {
        trial.EnsureValid();
        return new PaymentTerms(timing, trial.Kind, trial.Percent);
    }

    // The trial offer as a VO (for a caller computing price × (1 − n%), #7424). A method, not a property, so
    // EF does not attempt to map a nested complex type.
    public TrialOffer Trial() => new(TrialKind, TrialPercent);

    // Guards a value assembled from storage or hand-built: the timing must be a defined enum value and the
    // trial leaves must form a valid TrialOffer (a cast bogus Timing would otherwise round-trip through the
    // string column as a number).
    public void EnsureValid()
    {
        if (!Enum.IsDefined(Timing))
            throw new InvalidOperationException("schedule.payment_timing_invalid");

        Trial().EnsureValid();
    }
}
