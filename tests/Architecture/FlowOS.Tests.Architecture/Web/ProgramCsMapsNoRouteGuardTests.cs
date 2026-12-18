// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// net11 task 1.5 (#11829): Program.cs maps no route itself. The route table is HostEndpoints.MapFlowOsEndpoints(), in the order the file used to list it, so a second host
// (the native shell's, ADR-0033) picks areas by name instead of copying a list out of a composition root, and a new endpoint is one line in an area, not an edit to Program.cs.
public sealed class ProgramCsMapsNoRouteGuardTests
{
    private static readonly string Web = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    private static readonly Regex InlineRoute = new(@"\.Map(Get|Post|Put|Delete|Patch|Methods|Group|Fallback|HealthChecks)\s*\(", RegexOptions.CultureInvariant);

    [Fact]
    public void ProgramCs_MapsNoRouteItself_ItCallsTheTable()
    {
        var code = CodeLines(Path.Combine(Web, "Program.cs"));

        Assert.DoesNotContain(code, l => InlineRoute.IsMatch(l));
        Assert.Single(code, l => l.Contains(".MapFlowOsEndpoints()", StringComparison.Ordinal));
    }

    [Fact]
    public void TheTable_IsMadeOfNamedExtensions_NotOfInlineHandlers()
    {
        var code = CodeLines(Path.Combine(Web, "HostEndpoints.cs"));

        Assert.DoesNotContain(code, l => Regex.IsMatch(l, @"\.Map(Get|Post|Put|Delete|Patch|Methods)\s*\("));
        Assert.DoesNotContain(code, l => l.Contains("=>", StringComparison.Ordinal) && !l.Contains("HealthCheckFilters", StringComparison.Ordinal));
    }

    [Fact]
    public void TheDetector_SeesAnInlineRouteAndIgnoresAComment()
    {
        Assert.Matches(InlineRoute, "app.MapGet(\"/x\", () => 1);");
        Assert.Matches(InlineRoute, "app.MapHealthChecks(\"/health/live\");");
        Assert.DoesNotMatch(InlineRoute, "app.MapFlowOsEndpoints();");
        Assert.DoesNotContain(CodeLines(Path.Combine(Web, "Program.cs")), l => l.TrimStart().StartsWith("//", StringComparison.Ordinal));
    }

    private static List<string> CodeLines(string path)
        => File.ReadAllLines(path).Where(l => !string.IsNullOrWhiteSpace(l) && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).ToList();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")) && !File.Exists(Path.Combine(dir.FullName, "FlowOS.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
