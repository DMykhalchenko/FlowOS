// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// A person's facet (page-canon §1 — one person, multiple facets). Drives the top-bar role switcher.
public enum AppFacet
{
    Student,
    Teacher,
    Host,
}

// A selectable facet with its display label, passed to RoleFacetMenu (keeps the component i18n-free).
public sealed record FacetOption(AppFacet Facet, string Label);

// A facet the account does NOT yet hold, offered for activation in the header account menu (#2890 —
// moved out of the retired «Роль і студії» settings category). Teacher activation is a full-page POST
// (IsPost — it refreshes the auth cookie, which a circuit callback cannot); Host is a plain nav link.
public sealed record FacetActivation(AppFacet Facet, string Label, bool IsPost, string Target);

// #5612 — one of the /platform/* routes, offered in the header account menu only to an account
// authorized as PlatformAdmin. PlatformAdmin is authorization, not a facet (DEC-075): there is no
// dock key or feed ring to project these into (FlowDock is guarded to exactly three keys), so the
// account menu — already the home for identity/authorization-driven rows (#2890's activation rows,
// #5404's Feedback row) — carries them instead. Icon is a plain FlowIcon name (keeps the component
// i18n- and policy-free, same reasoning as FacetOption/FacetActivation above).
public sealed record PlatformLink(string Href, string Label, string Icon);
