// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture;

// net11 task 1.3 (#11827, ADR-0033). A component that names HttpContext cannot move into the shared UI library: the shell
// (MAUI) has no request. The pages ask IRequestContext / IClientStorage / IThemePreference instead. There are a few files
// to migrate over layers 2 and 3, so this is a ratchet: ComponentsHttpContextBaseline.txt lists the files that still name
// it. A file may not join the list, and a file that no longer names it must leave the list in the same change. App.razor is
// the host document and stays out of the scan.
public sealed class ComponentsHttpContextGuardTests
{
    private static readonly Regex Named = new(@"\bHttpContext\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void ComponentsNameHttpContextOnlyWhereTheBaselineSaysSo()
    {
        var root = FindRepoRoot();
        var components = Path.Combine(root, "src", "Web", "FlowOS.Web", "Components");
        var baseline = File.ReadAllLines(Path.Combine(root, "tests", "Architecture", "FlowOS.Tests.Architecture", "ComponentsHttpContextBaseline.txt"))
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToHashSet(StringComparer.Ordinal);

        var current = WebSources.Enumerate(components, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(components, f).Replace('\\', '/'))
            .Where(f => f != "App.razor")
            .Where(f => Named.IsMatch(File.ReadAllText(Path.Combine(components, f))))
            .ToHashSet(StringComparer.Ordinal);

        var joined = current.Except(baseline).Order(StringComparer.Ordinal).ToList();
        var left = baseline.Except(current).Order(StringComparer.Ordinal).ToList();

        Assert.True(joined.Count == 0, "A component names HttpContext; ask IRequestContext / IClientStorage instead (ADR-0033): " + string.Join(", ", joined));
        Assert.True(left.Count == 0, "No longer names HttpContext, remove from ComponentsHttpContextBaseline.txt: " + string.Join(", ", left));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
