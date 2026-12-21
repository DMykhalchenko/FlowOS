// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Billing;

// #3183 — the in-app upgrade destinations: the capabilities × plans comparison, for a space and for a teacher with no space of her own (#11976).
public static class PlanComparisonRoutes
{
    public const string Space = "/admin/settings/billing/plans";
    public const string Practitioner = "/practitioner/settings/billing/plans";
}
