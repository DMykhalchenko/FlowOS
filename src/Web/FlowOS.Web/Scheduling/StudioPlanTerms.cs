// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// The terms line of a plan, «групові · онлайн · 60 днів · 8 занять» — what the plan covers, how long it lasts, how many visits it
/// has; «без ліміту» for an unlimited one (owner 25.11, D52-X37). Exactly what a MembershipPlan carries, nothing invented
/// (spec → Абонементи: no description, no per-visit price): the visit count is ALWAYS shown, and nothing is guessed from the
/// plan's name — a studio names its plans freely, so «Абонемент на 8 занять» still says «8 занять» on its line. One formatter for the
/// page and for both of its views (the phone sheet and the 1440 tab), so they cannot say a plan differently.
/// </summary>
internal static class StudioPlanTerms
{
    public static string For(MembershipPlanDto plan, IStringLocalizer<PublicResource> words)
    {
        var parts = new List<string>(3);
        if (ScopeLine(plan, words) is { Length: > 0 } scope) parts.Add(scope);

        parts.Add(ProfileMetaFormatter.Plural(words, "StudioHome.PlanDays", plan.ValidityDays));
        parts.Add(plan.IsUnlimited
            ? words["StudioHome.PlanUnlimited"].Value
            : ProfileMetaFormatter.Plural(words, "StudioHome.PlanVisits", plan.VisitCount));

        return string.Join(" · ", parts);
    }

    private static readonly (PlanScope Area, string Key)[] ScopeAreas =
    [
        (PlanScope.Group, "StudioHome.PlanScope.Group"),
        (PlanScope.Individual, "StudioHome.PlanScope.Individual"),
        (PlanScope.Online, "StudioHome.PlanScope.Online"),
        (PlanScope.EventsAndWorkshops, "StudioHome.PlanScope.Events"),
        (PlanScope.Offsite, "StudioHome.PlanScope.Offsite"),
    ];

    /// <summary>«групові · онлайн» — the areas a plan covers (D19-M2, boards SpacePlans / BuyPlan); empty when it covers none. The first part of <see cref="For"/>, and the «Діє на» of the purchase page by itself.</summary>
    public static string ScopeLine(MembershipPlanDto plan, IStringLocalizer<PublicResource> words) => ScopeLine(plan.Scope, words);

    /// <summary>The same line for terms that are no longer a plan: a purchase's snapshot (a gift, #11551).</summary>
    public static string ScopeLine(PlanScope scope, IStringLocalizer<PublicResource> words) =>
        string.Join(" · ", ScopeAreas.Where(a => scope.HasFlag(a.Area)).Select(a => words[a.Key].Value));
}
