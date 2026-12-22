// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #11832 (net11 task 1.8), ADR-0033. The UI lives in FlowOS.Web.UI and the client interfaces and DTOs in FlowOS.Web.Contracts so that a second host (the
// native shell) can load them. That holds only while neither project reaches back to what a phone has no: the HTTP pipeline, a database, a module's
// Infrastructure, the host itself. The move was done layer by layer and nothing stopped a layer from taking such a reference back in. These tests do.
// What is still there is named in ui-rcl-boundary.txt and the list only shrinks: a new finding fails, and so does a line whose finding is gone.
public sealed class UiLibraryBoundaryGuardTests
{
    private const string BaselineFile = "tests/Architecture/FlowOS.Tests.Architecture/Web/Baselines/ui-rcl-boundary.txt";

    private static readonly string[] Projects = ["src/Web/FlowOS.Web.UI", "src/Web/FlowOS.Web.Contracts"];

    private static readonly string[] SourceTokens =
        ["HttpContext", "Microsoft.AspNetCore.Http", "Npgsql", "Microsoft.EntityFrameworkCore", ".Infrastructure"];

    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void NoFindingIsNewAndNoBaselineLineIsStale()
    {
        var found = Findings().ToHashSet(StringComparer.Ordinal);
        var allowed = ReadBaseline();

        var added = found.Except(allowed, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var stale = allowed.Except(found, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        Assert.True(
            added.Count == 0 && stale.Count == 0,
            $"New (the library or the contracts reach back to the host side — move the code, or the type behind an interface in FlowOS.Web.Contracts): [{string.Join("; ", added)}]. "
            + $"Gone (delete the line from {BaselineFile}): [{string.Join("; ", stale)}].");
    }

    [Fact]
    public void TheScannerSeesACodeLine_AndSkipsAComment()
    {
        var code = SourceFindings("x.cs", ["using Microsoft.AspNetCore.Http;", "var c = httpContext.HttpContext;"]).ToList();
        var comment = SourceFindings("x.cs", ["// Npgsql and HttpContext are named here", "    /// <c>HttpContext</c> is not available", "    * Microsoft.EntityFrameworkCore"]).ToList();

        Assert.Contains("x.cs\tMicrosoft.AspNetCore.Http", code);
        Assert.Contains("x.cs\tHttpContext", code);
        Assert.Empty(comment);
    }

    [Fact]
    public void TheProjectScannerSeesTheHostAndAnInfrastructureReference()
    {
        var found = ProjectFindings("p.csproj", [
            "<ProjectReference Include=\"..\\FlowOS.Web\\FlowOS.Web.csproj\" />",
            "<ProjectReference Include=\"..\\..\\Modules\\Memberships\\FlowOS.Modules.Memberships.Infrastructure\\FlowOS.Modules.Memberships.Infrastructure.csproj\" />",
            "<PackageReference Include=\"Npgsql.EntityFrameworkCore.PostgreSQL\" />",
            "<ProjectReference Include=\"..\\FlowOS.Web.Contracts\\FlowOS.Web.Contracts.csproj\" />"]).ToList();

        Assert.Contains("p.csproj\tProjectReference FlowOS.Web.csproj", found);
        Assert.Contains("p.csproj\tProjectReference *.Infrastructure", found);
        Assert.Contains("p.csproj\tPackageReference Npgsql/EntityFrameworkCore", found);
        Assert.Equal(3, found.Count);
    }

    private static IEnumerable<string> Findings()
    {
        foreach (var project in Projects)
        {
            var dir = Path.Combine(RepoRoot, project);
            foreach (var csproj in Directory.EnumerateFiles(dir, "*.csproj"))
                foreach (var f in ProjectFindings(Rel(csproj), File.ReadAllLines(csproj)))
                    yield return f;

            foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                         .Where(p => (p.EndsWith(".cs", StringComparison.Ordinal) || p.EndsWith(".razor", StringComparison.Ordinal)) && !InObjOrBin(p)))
                foreach (var f in SourceFindings(Rel(file), File.ReadAllLines(file)).Distinct(StringComparer.Ordinal))
                    yield return f;
        }
    }

    private static IEnumerable<string> SourceFindings(string path, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('*') || trimmed.StartsWith("/*", StringComparison.Ordinal))
                continue;
            foreach (var token in SourceTokens)
                if (line.Contains(token, StringComparison.Ordinal))
                    yield return $"{path}\t{token}";
        }
    }

    private static IEnumerable<string> ProjectFindings(string path, IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            if (line.Contains("<ProjectReference", StringComparison.Ordinal))
            {
                if (Regex.IsMatch(line, @"\.Infrastructure[\\/.]|\.Infrastructure\.csproj", RegexOptions.None, TimeSpan.FromSeconds(2)))
                    yield return $"{path}\tProjectReference *.Infrastructure";
                if (line.Contains("FlowOS.Web.csproj", StringComparison.Ordinal))
                    yield return $"{path}\tProjectReference FlowOS.Web.csproj";
            }
            else if (line.Contains("<PackageReference", StringComparison.Ordinal)
                && (line.Contains("Npgsql", StringComparison.Ordinal) || line.Contains("EntityFrameworkCore", StringComparison.Ordinal)))
            {
                yield return $"{path}\tPackageReference Npgsql/EntityFrameworkCore";
            }
            else if (line.Contains("<FrameworkReference", StringComparison.Ordinal) && line.Contains("Microsoft.AspNetCore.App", StringComparison.Ordinal))
            {
                yield return $"{path}\tFrameworkReference Microsoft.AspNetCore.App";
            }
        }
    }

    private static HashSet<string> ReadBaseline() =>
        File.ReadAllLines(Path.Combine(RepoRoot, BaselineFile))
            .Where(l => l.Length > 0 && l[0] != '#')
            .ToHashSet(StringComparer.Ordinal);

    private static bool InObjOrBin(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
        || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static string Rel(string full) => Path.GetRelativePath(RepoRoot, full).Replace('\\', '/');

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
