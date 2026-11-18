// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record MembershipDto(
    Guid Id,
    Guid ClientId,
    string PlanName,
    int RemainingVisits,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    // #5608 — RemainingVisits is 0 by construction for an unlimited membership (Membership.cs), not
    // "no visits left"; a caller displaying RemainingVisits as a visit count needs this to tell the two
    // apart. Defaulted so every existing positional construction of this DTO stays valid.
    bool IsUnlimited = false,
    // #6770/#7409 — the areas copied from the plan at issue time; Group for a membership issued without one.
    PlanScope Scope = PlanScopes.Default,
    // #8655 — expiry is derived from ValidUntil, never stored, so a reader that must tell «can be used today»
    // from «its term is over» cannot read Status. Both are answered by the aggregate for the studio's day the
    // query was given; null means no day was given, which is not a claim either way.
    bool? IsValidToday = null,
    bool? HasLapsed = null,
    // #8314 (D52-M3) — «закінчується» by the ONE rule (Membership.IsExpiringOn), answered for the same studio's day; null when no day was given.
    bool? IsExpiring = null,
    // #8314 — how many visits the membership has already taken; set by the window read only, which loads them (null elsewhere is not «none»).
    int? ConsumedVisits = null,
    // DEC-418 (#10847) — the pause allowance copied from the plan and the days of it already given to the term; null allowance = no rule.
    int? PauseDaysAllowed = null,
    int PauseDaysUsed = 0,
    // DEC-419 (#10848) — non-null while a first-visit term is still open: the latest day it may start.
    DateOnly? TermStartLatestOn = null)
{
    public bool CoversIndividualSessions => Scope.HasFlag(PlanScope.Individual);

    public static MembershipDto From(Membership m) => new(
        m.Id.Value, m.ClientId.Value, m.PlanName,
        m.RemainingVisits, m.Status.ToString(),
        m.ValidFrom, m.ValidUntil, m.IsUnlimited, m.Scope,
        PauseDaysAllowed: m.PauseDaysAllowed, PauseDaysUsed: m.PauseDaysUsed, TermStartLatestOn: m.TermStartLatestOn);

    public static MembershipDto From(Membership m, DateOnly studioToday) =>
        From(m) with { IsValidToday = m.IsValidOn(studioToday), HasLapsed = m.HasLapsedOn(studioToday), IsExpiring = m.IsExpiringOn(studioToday) };
}
