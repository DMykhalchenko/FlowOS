// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture;

// flowos-ops#3198. `./dev.ps1 guards` runs the classes of FastGuards.txt against a possibly STALE application build, in seconds. That is only honest while every listed
// class reads source text and nothing else: a guard that reflects over the built application (a DI container, `Assembly.GetTypes`) would answer from the old build and
// read green for a defect the current source has. So the list is held to its own claim, and to its documentation, which names every class and what the subset does not cover.
public sealed class FastGuardsListTests
{
    private const string ListFile = "FastGuards.txt";
    private const string DocFile = "docs/process/fast-architecture-guards.md";

    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ProjectDir = Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture");

    // What makes a guard depend on the built application. The same words the list was screened with (grep over the candidates), so a class that gains one is caught.
    private static readonly Regex Reflection = new(@"Assembly\.|typeof\(|GetTypes\(\)|WebApplicationFactory|Types\.InAssembl|ServiceCollection", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static TheoryData<string> Listed()
    {
        var data = new TheoryData<string>();
        foreach (var name in Names()) data.Add(name);
        return data;
    }

    [Fact]
    public void TheList_NamesAtLeastOneGuard_AndNoneTwice()
    {
        var names = Names();

        Assert.NotEmpty(names);
        Assert.Equal(names.Count, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [MemberData(nameof(Listed))]
    public void AListedGuard_IsAClassOfThisProject_ThatReadsNoBuiltApplication(string name)
    {
        var files = Directory.EnumerateFiles(ProjectDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => Regex.IsMatch(File.ReadAllText(f), $@"\bclass\s+{Regex.Escape(name)}\b", RegexOptions.CultureInvariant))
            .ToList();

        var file = Assert.Single(files);
        Assert.True(!Reflection.IsMatch(File.ReadAllText(file)), $"{name} reflects over the built application or builds its DI container; it answers from the build, not from the source, so it does not belong in {ListFile}.");
    }

    [Fact]
    public void TheDocument_NamesEveryListedGuard_AndSaysWhatTheSubsetDoesNotCover()
    {
        var doc = File.ReadAllText(Path.Combine(RepoRoot, DocFile.Replace('/', Path.DirectorySeparatorChar)));

        foreach (var name in Names())
            Assert.True(doc.Contains(name, StringComparison.Ordinal), $"{DocFile} does not name {name}, which {ListFile} lists.");

        Assert.Contains("Not covered", doc, StringComparison.Ordinal);
    }

    private static List<string> Names() =>
        File.ReadAllLines(Path.Combine(ProjectDir, ListFile))
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToList();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
