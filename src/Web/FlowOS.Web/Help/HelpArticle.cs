// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

/// <summary>Whose task the article is — the three groups of the help list (D52-H3, board DeskHelpArticle).</summary>
public enum HelpRole
{
    Learning,
    Teaching,
    Space,
}

/// <summary>
/// One numbered step of an article. <see cref="Selector"/> is the CSS selector of the control the number marker sits on — the capture run (tests/UI) finds the element by it and records its coordinates, so the marker is never placed by hand.
/// <see cref="Route"/> is the page of the step when it is not the article's (an app route, possibly a template such as <c>/s/{slug}/classes</c>); <see cref="At"/> is the concrete path the capture run opens when the route is a template;
/// <see cref="Do"/> is what the capture run does on the page before it takes the picture, when the step's screen is reached by an action rather than by an address (a sheet that opens on a tap): actions separated by « ;; » —
/// <c>click SELECTOR</c>, <c>?click SELECTOR</c> (only when the control is there — a phone and a desktop reach the same screen by different keys) <c>fill SELECTOR = text</c> and <c>key NAME</c> (a key pressed on the page, e.g. Escape closes a sheet).
/// </summary>
public sealed record HelpStep(int Number, string Title, string Text, string Selector, string? Route, string? At = null, string? Do = null);

/// <summary>An article of the help centre: one task, 3–6 steps (D52-H3). Written as markdown with frontmatter under docs/help/articles/.</summary>
public sealed record HelpArticle(
    string Slug,
    string Title,
    HelpRole Role,
    string Section,
    string Route,
    int Minutes,
    DateOnly Updated,
    IReadOnlyList<string> Related,
    IReadOnlyList<HelpStep> Steps,
    string IntroMarkdown)
{
    public int StepCount => Steps.Count;
}
