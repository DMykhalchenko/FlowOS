using FlowOS.Tools.GitHub.Ci.Models;
using FlowOS.Tools.GitHub.Common;
using System.Text.RegularExpressions;

namespace FlowOS.Tools.GitHub.Ci;

/// <summary>
/// Derives a CI routing decision from changed files (git diff) and issue labels.
/// No GitHub API calls — pure local computation.
/// </summary>
public sealed class CiRouteOperation
{
    // Paths that are documentation-only and do not require any test run.
    private static readonly string[] DocsOnlyPrefixes =
    [
        "docs/", "AGENTS.md", "CLAUDE.md", "README.md", "MEMORY.md",
        ".github/ISSUE_TEMPLATE/", ".github/pull_request_template.md",
    ];
    private static readonly string[] DocsOnlyExtensions = [".md", ".txt", ".png", ".svg", ".jpg", ".pdf"];

    // Maps domain label suffix → module name (matches src/Modules/<Name>/ and test project naming).
    private static readonly Dictionary<string, string> DomainLabelToModule = new(StringComparer.OrdinalIgnoreCase)
    {
        ["scheduling"]    = "Scheduling",
        ["booking"]       = "Booking",
        ["attendance"]    = "Attendance",
        ["memberships"]   = "Memberships",
        ["payments"]      = "Payments",
        ["notifications"] = "Notifications",
        ["crm"]           = "CRM",
        ["integrations"]  = "Integrations",
        ["gamification"]  = "Gamification",
        ["shop"]          = "Shop",
        ["analytics"]     = "Analytics",
        ["auth"]          = "Auth",
        ["practitioner"]  = "Practitioner",
        ["trust"]         = "Trust",
        ["telegram"]      = "Telegram",
        ["telegram-bot"]  = "Telegram",
        ["telegram-miniapp"] = "Telegram",
    };

    // Domain labels that are cross-cutting — they expand the scope to all modules.
    private static readonly HashSet<string> BroadDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "platform", "architecture", "quality", "security",
    };

    // Domain labels that are purely documentation — treat as docs-only.
    private static readonly HashSet<string> DocDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "documentation",
    };

    public Result<CiRouteResult> Execute(IReadOnlyList<string> labels, string? diffBase,
        IReadOnlyList<string>? changedFilesOverride = null)
    {
        var changedFiles = changedFilesOverride ?? GetChangedFiles(diffBase);
        var labelDerived = ResolveLabelModules(labels, out var isBroad, out var isDocLabel);
        var diffDerived = ResolveDiffModules(changedFiles, out var isDocsOnlyDiff, out var isBroadDiff);

        var docsOnly = (isDocLabel || isDocsOnlyDiff) && !isBroad && !isBroadDiff
            && changedFiles.Count > 0
            && labelDerived.Count == 0
            && diffDerived.Count == 0;

        if (docsOnly)
        {
            return Result<CiRouteResult>.Success(new CiRouteResult
            {
                DocsOnly = true,
                SkipTests = true,
                SkipReason = "All changed files are documentation — no tests required.",
                RunUnit = false,
                RunIntegration = false,
                RunArchitecture = false,
                RunFormat = true,
                ChangedFiles = changedFiles,
            });
        }

        var allBroad = isBroad || isBroadDiff;
        var affected = MergeModules(labelDerived, diffDerived, allBroad);
        var globs = BuildTestProjectGlobs(affected);

        return Result<CiRouteResult>.Success(new CiRouteResult
        {
            DocsOnly = false,
            SkipTests = false,
            RunUnit = true,
            RunIntegration = true,
            RunArchitecture = true,
            RunFormat = true,
            AffectedModules = affected,
            TestProjectGlobs = globs,
            LabelDerivedModules = labelDerived,
            DiffDerivedModules = diffDerived,
            ChangedFiles = changedFiles,
        });
    }

    private static IReadOnlyList<string> GetChangedFiles(string? diffBase)
    {
        // When no base is provided fall back to HEAD~1 so the command is useful locally.
        var gitArgs = diffBase is not null
            ? $"diff --name-only {diffBase}...HEAD"
            : "diff --name-only HEAD~1";

        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git", gitArgs)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using var proc = System.Diagnostics.Process.Start(psi);
            var output = proc?.StandardOutput.ReadToEnd() ?? string.Empty;
            proc?.WaitForExit();
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<string> ResolveLabelModules(
        IReadOnlyList<string> labels, out bool isBroad, out bool isDocLabel)
    {
        isBroad = false;
        isDocLabel = false;
        var modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var label in labels)
        {
            // Accept both "domain:scheduling" and bare "scheduling".
            var suffix = label.StartsWith("domain:", StringComparison.OrdinalIgnoreCase)
                ? label["domain:".Length..]
                : label;

            if (BroadDomains.Contains(suffix)) { isBroad = true; continue; }
            if (DocDomains.Contains(suffix)) { isDocLabel = true; continue; }

            if (DomainLabelToModule.TryGetValue(suffix, out var module))
                modules.Add(module);
        }

        return [.. modules];
    }

    private static IReadOnlyList<string> ResolveDiffModules(
        IReadOnlyList<string> files, out bool isDocsOnly, out bool isBroad)
    {
        isDocsOnly = false;
        isBroad = false;

        if (files.Count == 0)
        {
            isDocsOnly = false;
            isBroad = false;
            return [];
        }

        var modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nonDocCount = 0;

        foreach (var file in files)
        {
            var normalized = file.Replace('\\', '/');

            if (IsDocFile(normalized))
                continue;

            nonDocCount++;

            // Broad paths: BuildingBlocks or Web affect all modules.
            if (normalized.StartsWith("src/BuildingBlocks/", StringComparison.Ordinal) ||
                normalized.StartsWith("src/Web/", StringComparison.Ordinal))
            {
                isBroad = true;
                continue;
            }

            // Module source: src/Modules/<Name>/...
            var match = Regex.Match(normalized, @"^src/Modules/([^/]+)/", RegexOptions.IgnoreCase);
            if (match.Success)
            {
                modules.Add(match.Groups[1].Value);
                continue;
            }

            // Tool changes do not affect application test projects.
            if (normalized.StartsWith("tools/", StringComparison.Ordinal) ||
                normalized.StartsWith("scripts/", StringComparison.Ordinal))
                continue;

            // Any other non-doc change is treated as broad (e.g., root config, devops files).
            isBroad = true;
        }

        isDocsOnly = nonDocCount == 0;
        return isBroad ? [] : [.. modules];
    }

    private static bool IsDocFile(string path)
    {
        foreach (var prefix in DocsOnlyPrefixes)
        {
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        var ext = Path.GetExtension(path);
        return DocsOnlyExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<string> MergeModules(
        IReadOnlyList<string> label, IReadOnlyList<string> diff, bool broad)
    {
        if (broad) return [];
        var merged = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in label) merged.Add(m);
        foreach (var m in diff) merged.Add(m);
        return [.. merged.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)];
    }

    private static IReadOnlyList<string> BuildTestProjectGlobs(IReadOnlyList<string> modules)
    {
        if (modules.Count == 0) return [];

        var globs = new List<string>();
        foreach (var module in modules)
        {
            globs.Add($"tests/Unit/FlowOS.Tests.Unit.{module}.*");
            globs.Add($"tests/Integration/FlowOS.Tests.Integration.{module}.*");
        }

        return globs;
    }
}
