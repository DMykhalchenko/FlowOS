// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Tests.Architecture.Errors;

// #13171 — DomainErrorLocalizerTests walks the DomainErrorCodes constants, so a code thrown as a string literal is invisible to it. This guard walks the
// throws. The codes that had no text when it was written are listed in the baseline, which only shrinks: a new literal code needs a uk and an en text.
public sealed class LiteralDomainCodesHaveTextGuardTests
{
    private static readonly Regex DotKeyedThrow = new(
        @"new\s+InvalidOperationException\(\s*""(?<key>[a-z][a-zA-Z0-9_]*(\.[a-zA-Z0-9_]+)+)""",
        RegexOptions.CultureInvariant);

    private const string Baseline = "tests/Architecture/FlowOS.Tests.Architecture/Errors/LiteralDomainCodesWithoutTextBaseline.txt";

    [Fact]
    public void ALiteralCodeWithoutText_IsInTheBaseline()
    {
        var added = WithoutText().Except(Recorded()).Order(StringComparer.Ordinal).ToList();

        Assert.True(added.Count == 0, "These thrown codes have no text. Add a uk and an en entry to DomainErrorLocalizer:\n  " + string.Join("\n  ", added));
    }

    [Fact]
    public void TheBaseline_HoldsOnlyCodesStillWithoutText()
    {
        var stale = Recorded().Except(WithoutText()).Order(StringComparer.Ordinal).ToList();

        Assert.True(stale.Count == 0, $"Remove these lines from {Baseline}; they have a text now or are no longer thrown:\n  " + string.Join("\n  ", stale));
    }

    private static HashSet<string> Recorded() =>
        File.ReadAllLines(Path.Combine(RepoRoot(), Baseline)).Where(l => l.Length > 0 && l[0] != '#').ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> WithoutText() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => DotKeyedThrow.Matches(File.ReadAllText(f)).Select(m => m.Groups["key"].Value))
            .Where(code => !DomainErrorLocalizer.TryLocalize(code, out _, "en") || !DomainErrorLocalizer.TryLocalize(code, out _, "uk-UA"))
            .ToHashSet(StringComparer.Ordinal);

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "FlowOS.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}
