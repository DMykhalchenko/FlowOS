// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-250 D21-P2/K2 — the shape of a class's first-lesson offer: no offer, free, or a percentage off.
// `Percent` carries the number (1–99) on TrialOffer; `None` and `Free` carry none. Persisted as a STRING
// (see SchedulingDbContext), so the ordinal is not load-bearing; the numbers are pinned for readability.
public enum TrialOfferKind
{
    None = 0,
    Free = 1,
    Percent = 2,
}
