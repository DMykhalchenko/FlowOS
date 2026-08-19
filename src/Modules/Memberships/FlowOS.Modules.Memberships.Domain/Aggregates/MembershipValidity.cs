// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// #3733 — the inclusive-validity arithmetic, in ONE place.
///
/// <para>Two aggregates need it: <see cref="MembershipPlan"/> (the live catalog entry) and
/// <see cref="MembershipPurchase"/> (a frozen snapshot of one). Writing the formula twice is how the two
/// drift, and this particular formula is off by a day in the direction that gives away a day nobody sold —
/// or, for a plan of 1, describes a two-day pass. #3729 put it on the plan precisely so the purchase chain
/// would not each compute it; extracting it here keeps that true now that a second holder exists.</para>
/// </summary>
internal static class MembershipValidity
{
    /// <summary>
    /// The window a membership issued on <paramref name="firstDay"/> carries, for a term of
    /// <paramref name="validityDays"/> days counted INCLUSIVELY — so a 1-day term is valid for its first
    /// day only and ends on it, never on the next.
    ///
    /// <para>Both ends are collapsed to midnight UTC, which is what <c>Membership.Create</c> does to
    /// whatever it is handed (#3075). Done here too so the value this returns is the value that gets
    /// stored, rather than one that merely survives normalisation — a caller comparing this window against
    /// a stored one must not find them different. A membership boundary is a DATE, never an instant
    /// (#3066), which is why the argument is a day and not a timestamp.</para>
    /// </summary>
    internal static (DateTimeOffset ValidFrom, DateTimeOffset ValidUntil) WindowFrom(DateOnly firstDay, int validityDays)
    {
        var from = new DateTimeOffset(firstDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return (from, from.AddDays(validityDays - 1));
    }
}
