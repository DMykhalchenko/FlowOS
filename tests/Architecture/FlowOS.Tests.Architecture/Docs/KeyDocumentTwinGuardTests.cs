// SPDX-License-Identifier: Apache-2.0

using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// #12546 — the key documents a reader meets first each have a Ukrainian twin (<c>X.md</c> → <c>X.uk.md</c>), and
/// the two stay in step: a change to one changes the other in the same PR (<c>docs/process/change-rules.md</c> →
/// <i>Ukrainian twins</i>).
///
/// What a test can hold, it holds: both files exist, each links the other in its opening lines, and both have the
/// same number of <c>##</c> sections — so a section added to one side alone fails the build. What it cannot hold is
/// that the prose says the same thing; that stays with the author and the reviewer.
/// </summary>
public sealed partial class KeyDocumentTwinGuardTests
{
    private const int OpeningLines = 5;

    private static readonly string RepoRoot = FindRepoRoot();

    public static readonly TheoryData<string> KeyDocuments = new()
    {
        "README.md",
        "CONTRIBUTING.md",
        "CODE_OF_CONDUCT.md",
        "SECURITY.md",
        "DCO.md",
        "TRADEMARKS.md",
        "docs/README.md",
    };

    [GeneratedRegex(@"^## ", RegexOptions.Multiline)]
    private static partial Regex SectionHeading();

    [Theory]
    [MemberData(nameof(KeyDocuments))]
    public void TheKeyDocument_AndItsUkrainianTwin_LinkEachOther(string english)
    {
        var ukrainian = TwinOf(english);
        var englishPath = Path.Combine(RepoRoot, english);
        var ukrainianPath = Path.Combine(RepoRoot, ukrainian);

        Assert.True(File.Exists(englishPath), $"{english} is gone; remove it from the list together with its twin.");
        Assert.True(File.Exists(ukrainianPath), $"{english} has no Ukrainian twin at {ukrainian}.");

        Assert.True(LinksTo(Opening(englishPath), Path.GetFileName(ukrainian)),
            $"{english} must link {Path.GetFileName(ukrainian)} in its first {OpeningLines} lines.");
        Assert.True(LinksTo(Opening(ukrainianPath), Path.GetFileName(english)),
            $"{ukrainian} must link {Path.GetFileName(english)} back in its first {OpeningLines} lines.");
    }

    [Theory]
    [MemberData(nameof(KeyDocuments))]
    public void TheKeyDocument_AndItsUkrainianTwin_HaveTheSameSections(string english)
    {
        var ukrainian = TwinOf(english);
        var englishSections = SectionHeading().Matches(File.ReadAllText(Path.Combine(RepoRoot, english))).Count;
        var ukrainianSections = SectionHeading().Matches(File.ReadAllText(Path.Combine(RepoRoot, ukrainian))).Count;

        Assert.True(englishSections > 0, $"{english} has no ## section — the count measures nothing.");
        Assert.True(englishSections == ukrainianSections,
            $"{english} has {englishSections} ## sections and {ukrainian} has {ukrainianSections}: a change to one "
            + "changes the other in the same PR (docs/process/change-rules.md → Ukrainian twins).");
    }

    // The control: the link check can say «no». A file name that is not in the opening must not count as linked.
    [Fact]
    public void TheLinkCheck_RefusesAMissingLink()
    {
        Assert.False(LinksTo("**English** · [Українська](OTHER.uk.md)", "README.uk.md"));
        Assert.True(LinksTo("**English** · [Українська](README.uk.md)", "README.uk.md"));
    }

    private static string TwinOf(string english) => english[..^".md".Length] + ".uk.md";

    private static string Opening(string path) =>
        string.Join('\n', File.ReadLines(path).Take(OpeningLines));

    private static bool LinksTo(string text, string fileName) =>
        text.Contains($"]({fileName})", StringComparison.Ordinal);

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
