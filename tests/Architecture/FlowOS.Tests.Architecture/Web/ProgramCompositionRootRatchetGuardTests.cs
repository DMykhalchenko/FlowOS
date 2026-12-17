// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Program.cs is the composition root, and almost every PR edited it — 2167 lines, 794 of them <c>builder.Services.Add…</c> on
/// 2026-11-24 — so each PR conflicted or fell «behind main» over a line it did not care about (#11377). The convention
/// (docs/architecture/web-composition-root.md): a module's Web registrations live in one <c>Add&lt;Module&gt;Web()</c> extension next
/// to that module's Web code, and Program.cs is the ORDERED list of those calls plus the pipeline.
///
/// This guard keeps the file from growing back. <c>Baselines/program-cs-composition.txt</c> holds two numbers, measured on the
/// code lines of Program.cs (comment-only lines do not count): how many lines it has and how many statements reach into
/// <c>builder.Services</c> directly. Both may only shrink. A new registration goes into an extension; a PR that moves some out
/// lowers the baseline in the same change (the test asks for it once the code is 25 below it, so a baseline never keeps room
/// for a regrowth, and a PR that trims a few lines is not forced to touch the file).
/// </summary>
public sealed class ProgramCompositionRootRatchetGuardTests
{
    private const int LowerAtLeastBy = 25;

    private static readonly string Root = FindRepoRoot();

    private static readonly Regex ServicesAccess = new(@"\bbuilder\.Services\b", RegexOptions.Compiled);

    [Fact]
    public void ProgramCs_DoesNotGrowPastItsBaseline()
    {
        var baseline = LoadBaseline();
        var (lines, direct) = Measure();

        Assert.True(
            lines <= baseline["lines"],
            $"Program.cs has {lines} code lines, the baseline is {baseline["lines"]}. Put the new registration in the Add<Module>Web() "
            + "extension of its module (docs/architecture/web-composition-root.md) instead of Program.cs.");
        Assert.True(
            direct <= baseline["direct-registrations"],
            $"Program.cs reaches into builder.Services {direct} times, the baseline is {baseline["direct-registrations"]}. A registration of a "
            + "module's Web type belongs in that module's Add<Module>Web() extension.");
    }

    [Fact]
    public void TheBaseline_ShrinksWithTheCode()
    {
        var baseline = LoadBaseline();
        var (lines, direct) = Measure();

        Assert.True(
            baseline["lines"] - lines < LowerAtLeastBy,
            $"Program.cs now has {lines} code lines and the baseline still says {baseline["lines"]}: lower it in Baselines/program-cs-composition.txt.");
        Assert.True(
            baseline["direct-registrations"] - direct < LowerAtLeastBy,
            $"Program.cs now reaches into builder.Services {direct} times and the baseline still says {baseline["direct-registrations"]}: lower it.");
    }

    [Fact]
    public void TheMeasure_CountsCodeNotComments()
    {
        var (lines, direct) = Measure(
            [
                "// builder.Services.AddScoped<X>();",
                "builder.Services.AddScoped<X>();",
                "",
                "   builder.Services.Configure<Y>(builder.Configuration.GetSection(\"Y\"));",
                "var app = builder.Build();",
            ]);

        Assert.Equal(3, lines);
        Assert.Equal(2, direct);
    }

    private static (int Lines, int Direct) Measure() =>
        Measure(File.ReadAllLines(Path.Combine(Root, "src", "Web", "FlowOS.Web", "Program.cs")));

    private static (int Lines, int Direct) Measure(IEnumerable<string> source)
    {
        var code = source.Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).ToList();
        return (code.Count, code.Count(l => ServicesAccess.IsMatch(l)));
    }

    private static Dictionary<string, int> LoadBaseline()
    {
        var path = Path.Combine(Root, "tests", "Architecture", "FlowOS.Tests.Architecture", "Web", "Baselines", "program-cs-composition.txt");
        return File.ReadAllLines(path)
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Select(l => l.Split('\t'))
            .ToDictionary(p => p[0], p => int.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root (AGENTS.md) not found.");
    }
}
