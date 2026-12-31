// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Web.Feed;

// #9759 — «Актуальне» drew «Знайти» twice: the page's own key (→ /practitioners) and the empty-cell card of the assist provider (→ /discover). `/discover` only redirects to the catalogue
// (DiscoverPage), so the two are ONE destination under two addresses, and a merge that compared the literal addresses kept both. A key is a destination, not a spelling.
public static class DockPageActionTargets
{
    // The public catalogue of practitioners — what «Знайти» opens.
    public const string Catalogue = "/practitioners";

    // The form of a new class — what «Заняття» opens.
    public const string NewClass = "/admin/schedule/new";

    // The form of the person's own request, over «Мої запити» — what «Запит» opens where the screen has no form of its own (the app, #13957).
    public const string NewRequest = FlowOS.Web.Relationships.SeekRoutes.MyRequestsNewPath;

    // The addresses that are the same destination as another one: `/discover` redirects (replace) to the catalogue.
    public static string? Canonical(string? href) => href switch
    {
        null => null,
        "/discover" => Catalogue,
        _ => href,
    };

    // The page's own actions, then the assist's: an assist action whose destination a key already has is NOT added again. An action with no address (it runs a handler) is never a repeat.
    public static IReadOnlyList<DockPageAction> WithAssist(IReadOnlyList<DockPageAction> actions, IEnumerable<DockPageAction> assist)
    {
        var all = actions.ToList();
        foreach (var candidate in assist)
            if (candidate.Href is null || all.All(a => Canonical(a.Href) != Canonical(candidate.Href)))
                all.Add(candidate);

        return all;
    }
}
