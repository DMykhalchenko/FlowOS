// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// The text of the host's composition root: Program.cs plus every <c>*WebExtensions.cs</c> it calls (#11377) and the route table <c>HostEndpoints.cs</c> (#11829). A guard that asks
/// «is X registered» reads this, not Program.cs alone, so moving a registration into its module's extension does not turn it red.
/// </summary>
internal static class CompositionRootText
{
    public static string Read(string repoRoot)
    {
        var web = Path.Combine(repoRoot, "src", "Web", "FlowOS.Web");
        var files = new[] { Path.Combine(web, "Program.cs"), Path.Combine(web, "HostEndpoints.cs") }
            .Concat(WebSources.Enumerate(web, "*WebExtensions.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal));

        return string.Join('\n', files.Select(File.ReadAllText));
    }
}
