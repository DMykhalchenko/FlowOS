// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

/// <summary>Whose task the article is — the three groups of the help list (D52-H3, board DeskHelpArticle).</summary>
public enum HelpRole
{
    Learning,
    Teaching,
    Space,
}

/// <summary>One numbered step of an article. <see cref="Selector"/> is the CSS selector of the control the number marker sits on — the capture run (tests/UI) finds the element by it and records its coordinates, so the marker is never placed by hand.</summary>
public sealed record HelpStep(int Number, string Title, string Text, string Selector, string? Route);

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
