// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

/// <summary>A picture of a step: <see cref="File"/> is relative to /help/shots/ of the site.</summary>
public sealed record HelpLibraryShot(int Width, string Theme, string File, int ImageWidth, int ImageHeight, HelpShotMarker Marker);

public sealed record HelpLibraryStep(int Number, string Title, string Text, string? Route, IReadOnlyList<HelpLibraryShot> Shots);

public sealed record HelpLibraryArticle(
    string Slug, string Title, HelpRole Role, string Section, string Route, int Minutes, DateOnly Updated, IReadOnlyList<string> Related, IReadOnlyList<HelpLibraryStep> Steps, string IntroMarkdown);

/// <summary>The published help for a reader that has no articles of its own (#14041): what the site shows, without what only the capture run needs.</summary>
/// <param name="ClassCatalogue">Whether <c>/classes</c> exists: the article about booking leads there only then.</param>
public sealed record HelpLibrary(IReadOnlyList<HelpLibraryArticle> Articles, bool ClassCatalogue)
{
    public static HelpLibrary Of(IHelpCatalogue articles, IHelpShotCatalogue shots, bool classCatalogue) => new(
        [.. articles.All.Select(a => new HelpLibraryArticle(
            a.Slug, a.Title, a.Role, a.Section, a.Route, a.Minutes, a.Updated, a.Related,
            [.. a.Steps.Select(s => new HelpLibraryStep(s.Number, s.Title, s.Text, s.Route,
                [.. shots.For(a.Slug, s.Number).Select(p => new HelpLibraryShot(p.Width, p.Theme, p.File, p.ImageWidth, p.ImageHeight, p.Marker))]))],
            a.IntroMarkdown))],
        classCatalogue);
}
