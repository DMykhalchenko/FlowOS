// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Web.Help;

public interface IHelpShotCatalogue
{
    /// <summary>The release window of the run that took the pictures, or null when there is no run yet.</summary>
    string? Window { get; }

    IReadOnlyList<HelpShot> For(string slug, int step);
}
