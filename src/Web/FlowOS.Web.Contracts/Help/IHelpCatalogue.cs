// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Help;

public interface IHelpCatalogue
{
    IReadOnlyList<HelpArticle> All { get; }

    /// <summary>Files that did not parse — named so a broken article is a visible finding, not a silently missing page.</summary>
    IReadOnlyList<string> Failed { get; }

    HelpArticle? Find(string slug);

    /// <summary>Articles of one role, in the order the files name them.</summary>
    IReadOnlyList<HelpArticle> OfRole(HelpRole role);

    /// <summary>
    /// The article of the page at <paramref name="path"/> (an app path with its query; a fragment, a trailing slash and case are ignored) — what the «?» key opens.
    /// An article whose own <c>route</c> is the path wins; otherwise the first article one of whose steps is on that path (a step on another page: the wizard of a series).
    /// Ties go to the file order. Null when no article speaks of the page — and then there is no key.
    /// </summary>
    HelpArticle? ForRoute(string path);

    /// <summary>Case-insensitive match of every word of <paramref name="query"/> against the title, the section and the step titles.</summary>
    IReadOnlyList<HelpArticle> Search(string query);
}
