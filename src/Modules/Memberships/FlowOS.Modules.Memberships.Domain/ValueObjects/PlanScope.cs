// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

/// <summary>
/// DEC-241 (#7409) — the areas a membership plan «діє на». Persisted by ORDINAL as a bit set, so a value is
/// only ever appended and carries its number. It replaces the single flag <c>CoversIndividualSessions</c>,
/// which now reads as <see cref="Individual"/>. A slot has areas of its own (see <see cref="Covers"/>).
/// </summary>
[Flags]
public enum PlanScope
{
    None = 0,
    Group = 1,
    Individual = 2,
    Online = 4,
    EventsAndWorkshops = 8,

    /// <summary>Stored, not applied until the class has a place property (#7346).</summary>
    Offsite = 16,
}

public static class PlanScopes
{
    /// <summary>What booking enforces today: every area except <see cref="PlanScope.Offsite"/>.</summary>
    public const PlanScope Applied = PlanScope.Group | PlanScope.Individual | PlanScope.Online | PlanScope.EventsAndWorkshops;

    public const PlanScope All = Applied | PlanScope.Offsite;

    /// <summary>The plan that existed before areas: group classes only.</summary>
    public const PlanScope Default = PlanScope.Group;

    /// <summary>Throws <c>membership.plan_scope_invalid</c> for an unknown bit or a set that applies to nothing.</summary>
    public static PlanScope Ensure(PlanScope scope)
    {
        if ((scope & ~All) != 0 || (scope & Applied) == 0)
            throw new InvalidOperationException("membership.plan_scope_invalid");

        return scope;
    }

    /// <summary>
    /// True when a plan of <paramref name="held"/> may pay for a class whose areas are <paramref name="classAreas"/>.
    /// ANY shared applied area covers: an online group class belongs to Group and Online, so a plan with either
    /// pays for it — which keeps every plan that covered it before areas existed covering it now.
    /// </summary>
    public static bool Covers(PlanScope held, PlanScope classAreas) => (held & classAreas & Applied) != 0;
}
