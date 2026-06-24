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
