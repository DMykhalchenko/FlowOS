// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Help;

public interface IHelpShotCatalogue
{
    /// <summary>The release window of the run that took the pictures, or null when there is no run yet.</summary>
    string? Window { get; }

    /// <summary>What stands before the file name of a picture: a path of this site, or the site's address for a screen that is not on it.</summary>
    string Root => "/help/shots/";

    IReadOnlyList<HelpShot> For(string slug, int step);
}
