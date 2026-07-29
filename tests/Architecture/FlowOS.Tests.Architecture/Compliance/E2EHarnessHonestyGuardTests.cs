using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Compliance;

/// <summary>
/// Guards the rule behind #3390, not the seventeen instances of it.
///
/// An early return from an xUnit test method is a PASS. So a scenario that cannot obtain its
/// preconditions — no credentials, no seeded data, no slot id — and returns instead of skipping
/// reports success for a test that executed none of its assertions. That is worse than no test,
/// because everyone believes the coverage exists: BookingFlowTests was green and had never booked
/// anything, SignInTests was green and had never signed anyone in.
///
/// This guard lives in the Architecture project on purpose. The E2E suite is excluded from every
/// gate (<c>Category!=RequiresE2E</c>), so a guard inside it would be as unobserved as the defect
/// it watches for. Here it runs on every push.
/// </summary>
public sealed class E2EHarnessHonestyGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string ScenariosDir => Path.Combine(
        RepoRoot, "tests", "UI", "FlowOS.UI.E2E.Tests", "Scenarios");

    [Fact]
    public void E2EScenario_NeverReturnsEarly_BecauseAnEarlyReturnIsAPass()
    {
        var violations = new List<string>();

        foreach (var file in ScenarioFiles())
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (Regex.IsMatch(lines[i], @"(^\s*|[{};)]\s*)return\s*;"))
                    violations.Add($"{Path.GetRelativePath(RepoRoot, file)}:{i + 1}: {lines[i].Trim()}");
            }
        }

        Assert.True(
            violations.Count == 0,
            "An E2E scenario must assert or skip — never return. xUnit reports an early return as a " +
            "PASS, so these tests would go green without running (#3390). Use Skip.If/Skip.IfNot for a " +
            "missing precondition, or Assert for a control that must be present:\n  " +
            string.Join("\n  ", violations));
    }

    [Fact]
    public void E2EScenario_UsesSkippableAttributes_SoASkipIsReportedAsASkip()
    {
        var violations = new List<string>();

        foreach (var file in ScenarioFiles())
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var trimmed = lines[i].Trim();
                if (trimmed is "[Fact]" or "[Theory]")
                    violations.Add($"{Path.GetRelativePath(RepoRoot, file)}:{i + 1}: {trimmed}");
            }
        }

        Assert.True(
            violations.Count == 0,
            "Every E2E scenario must be [SkippableFact] / [SkippableTheory]. A SkipException thrown " +
            "from a plain [Fact] is reported as a FAILURE, so a legitimately unrunnable test would " +
            "read as a broken one:\n  " + string.Join("\n  ", violations));
    }

    [Fact]
    public void E2EScenario_DoesNotReimplementSignIn_ItGoesThroughAuthHelper()
    {
        var violations = new List<string>();

        foreach (var file in ScenarioFiles())
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                // Filling a password field is the tell: whatever the method is called, a scenario
                // that types credentials is signing in by hand.
                if (Regex.IsMatch(lines[i], @"FillAsync\(\s*""[^""]*[Pp]assword"))
                    violations.Add($"{Path.GetRelativePath(RepoRoot, file)}:{i + 1}: {lines[i].Trim()}");
            }
        }

        Assert.True(
            violations.Count == 0,
            "A scenario must authenticate through AuthHelper, never by driving the sign-in form itself. " +
            "Three classes kept private copies of that routine; when the sign-in markup changed, #3390 " +
            "fixed AuthHelper and the copies kept clicking a selector that no longer existed (#3398). " +
            "One sign-in path means one place to fix:\n  " + string.Join("\n  ", violations));
    }

    [Fact]
    public void GuardItself_HasScenariosToInspect()
    {
        // Without this, both guards above pass vacuously if the directory is ever moved or renamed —
        // an empty violation list over an empty file list is the same green as a clean suite.
        Assert.True(
            ScenarioFiles().Count > 0,
            $"No E2E scenario files found under {ScenariosDir} — the guards above would pass vacuously.");
    }

    private static List<string> ScenarioFiles() =>
        Directory.Exists(ScenariosDir)
            ? [.. Directory.EnumerateFiles(ScenariosDir, "*.cs", SearchOption.AllDirectories)]
            : [];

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
