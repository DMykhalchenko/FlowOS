// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.ValueObjects;

// The year a practitioner began their practice — the source for "N років практики" on the Discover hero
// (#2818, owner ruling Danylo 2026-07-21: a NEW owner-editable field, NOT derived from platform history).
// A teacher's real-world years predate their FlowOS profile, and a reputation surface may omit but must
// not understate — so this is self-declared, mirroring Location/Bio's value-object shape. Absence is a
// null `PracticeSince?` on the aggregate; clearing is ClearPracticeSince(), never a sentinel year.
//
// The lower bound is validated here (a typo like 1200 is not a practice year); the "not in the future"
// bound needs the current year and so lives on the aggregate's SetPracticeSince(year, now), keeping the
// value object free of a clock dependency.
public readonly record struct PracticeSince
{
    public const int EarliestYear = 1900;

    public int Year { get; }

    public PracticeSince(int year)
    {
        if (year < EarliestYear)
            throw new InvalidOperationException("practitioner.practice_since_too_early");

        Year = year;
    }

    // Whole years of practice as of `currentYear`, never negative (a same-year start reads as 0, which the
    // hero renders as «цьогоріч», not «0 років»).
    public int YearsAsOf(int currentYear) => Math.Max(0, currentYear - Year);
}
