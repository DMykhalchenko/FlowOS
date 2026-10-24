// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// «N занять» / «Безліміт» · «строк дії: N дн.» — exactly what a MembershipPlan carries, nothing invented (spec → Абонементи:
/// no description, no per-visit price). One formatter for the section of the page and for its sheet, so the two cannot say a
/// plan differently.
/// </summary>
internal static class StudioPlanTerms
{
    public static string For(MembershipPlanDto plan, IStringLocalizer<PublicResource> words)
    {
        var visits = plan.IsUnlimited
            ? words["StudioHome.PlanUnlimited"].Value
            : string.Format(CultureInfo.CurrentCulture, words["StudioHome.PlanVisits"].Value, plan.VisitCount);
        var validity = string.Format(CultureInfo.CurrentCulture, words["StudioHome.PlanValidity"].Value, plan.ValidityDays);
        return $"{visits} · {validity}";
    }
}
