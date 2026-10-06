namespace FlowOS.UI.E2E.Tests.Infrastructure;

/// <summary>
/// The <c>/admin/*</c> list routes that epic #2473 folded into feed cells. Each survives only as a
/// redirect-only shell — a `.razor` with a `@page`, a comment, and one `NavigateTo(..., replace: true)`.
///
/// This map exists because a test may legitimately name either side, and the two mean different things:
/// asserting that the redirect route does not error belongs on <see cref="Route"/>, while asserting
/// anything about rendered CONTENT belongs on <see cref="Replacement"/> — Playwright follows the
/// redirect, so a content assertion written against the old route silently asserts the new surface
/// under the old name, and a failure then points the reader at a 32-line shell (#3423).
///
/// <c>FoldedRouteDeclarationGuardTests</c> in <c>tests/Architecture</c> holds this list to the code: it
/// discovers the redirect-only shells in <c>src/Web</c> and fails if the two sets differ in either
/// direction. So folding the next screen turns that guard red until this map acknowledges it, which is
/// the step that was missing when the CRM screen was folded and its tests were not.
/// </summary>
public static class FoldedRoutes
{
    public sealed record Folded(string Route, string Replacement, string Issue);

    public static readonly IReadOnlyList<Folded> All =
    [
        new("/admin/crm", "/me/feed?group=clients", "#2540/#2613"),
        new("/admin/bookings", "/me/feed?group=bookings", "#2536"),
        new("/admin/schedule", "/me/feed?group=studio&view=all", "#2473/#6269"),
        new("/admin/memberships", "/me/feed?group=memberships", "#2473"),
        // #6954 — the page catalogues moved from the feed into the settings tree (epic #6941); both
        // content index routes are now redirects into it. («Сторінки студії» / «Сторінки».)
        new("/admin/content", "/settings?active=space-pages", "#2473/#6954"),
        new("/practitioner/content", "/settings?active=pages", "#6954"),

        // Not #2473 folds — route CONSOLIDATIONS, found by the guard rather than by anyone reading the
        // suite. Listed here because the hazard is identical: the E2E suite names them, Playwright follows
        // the redirect, and a content assertion would report the shell's name.
        new("/account/register", "/account/sign-in?mode=register", "TRC-UI-AUTH-001"),
        new("/practitioner/calendar", "/calendar", "#2473"),

        // #6951 — the three per-facet settings rings became one unified tree (epic #6941); the old routes are
        // redirects into it, and each translates its own `?active=` ids.
        new("/me/settings", "/settings", "#6951"),
    ];

    /// <summary>The surface a content assertion should target for a folded route.</summary>
    public static string ReplacementFor(string route) =>
        All.FirstOrDefault(f => f.Route == route)?.Replacement
        ?? throw new ArgumentOutOfRangeException(nameof(route), route, "Not a folded route.");
}
