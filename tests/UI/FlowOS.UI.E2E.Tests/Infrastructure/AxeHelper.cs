using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;

namespace FlowOS.UI.E2E.Tests.Infrastructure;

public static class AxeHelper
{
    private const int MaxNodesShown = 8;
    private const int MaxTextShown = 160;

    // excludeSelectors: purely decorative regions that are ALSO aria-hidden="true" (so already
    // outside the accessibility tree) — e.g. Home's .lp-b2-wheel, a blurred/faded 3D carousel of
    // illustrative cards where the real content is the adjacent, non-hidden heading/copy. axe's
    // color-contrast rule checks visual perception regardless of aria-hidden, so it still flags
    // faded/blurred decoration; excluding it here is axe's documented mechanism for exactly this
    // judged case, not a way to hide a real violation — every excluded selector must already be
    // aria-hidden AND non-essential to the page's meaning (#3393).
    public static async Task AssertNoWcagViolationsAsync(IPage page, params string[] excludeSelectors)
    {
        var results = excludeSelectors.Length == 0
            ? await page.RunAxe()
            : await page.RunAxe(new AxeRunContext
            {
                Exclude = excludeSelectors.Select(s => new AxeSelector(s)).ToList(),
            });
        var violations = results.Violations
            .Where(v => v.Impact is "critical" or "serious")
            .ToArray();

        if (violations.Length == 0) return;

        // #11476 — a count alone could not tell a real colour from a frame caught mid-animation; the first nodes, with axe's own
        // measurement (ratio, foreground, background), can.
        var details = string.Join("\n  ", violations.Select(v =>
            $"[{v.Impact}] {v.Id}: {v.Description} (nodes: {v.Nodes.Length})"
            + string.Concat(v.Nodes.Take(MaxNodesShown).Select(n =>
                $"\n      {Shorten(n.Html)} — {Shorten(string.Join("; ", n.Any.Concat(n.All).Concat(n.None).Select(c => c.Message)))}"))));
        Assert.Fail($"WCAG AA violations on {page.Url}:\n  {details}");
    }

    private static string Shorten(string? text) =>
        text is null ? "" : text.Length <= MaxTextShown ? text : text[..MaxTextShown] + "…";
}
