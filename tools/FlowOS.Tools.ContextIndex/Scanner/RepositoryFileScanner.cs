using FlowOS.Tools.ContextIndex.Models;

namespace FlowOS.Tools.ContextIndex.Scanner;

internal static class RepositoryFileScanner
{
    private static readonly string[] DocExtensions = [".md"];
    private static readonly string[] ConfigExtensions = [".json"];

    public static IEnumerable<ContextIndexEntry> Scan(string repositoryRoot, List<string> warnings)
    {
        var now = DateTime.UtcNow.ToString("o");
        var entries = new List<ContextIndexEntry>();

        ScanDirectory(repositoryRoot, "docs", DocExtensions, "doc", 1, entries, warnings, now);
        ScanDirectory(repositoryRoot, "scripts/github", ConfigExtensions, "config", 1, entries, warnings, now);
        ScanTemplates(repositoryRoot, entries, warnings, now);
        ScanGeneratedReports(repositoryRoot, entries, warnings, now);
        ScanSourceModules(repositoryRoot, entries, warnings, now);

        return entries;
    }

    private static void ScanDirectory(
        string root, string relativePath, string[] extensions,
        string kind, int sourceRank,
        List<ContextIndexEntry> entries, List<string> warnings, string now)
    {
        var dir = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(dir))
        {
            warnings.Add($"Optional scan path not found: {relativePath}");
            return;
        }

        foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            if (!extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                continue;

            var rel = ToForwardSlash(Path.GetRelativePath(root, file));
            entries.Add(BuildEntry(root, rel, kind, sourceRank, now));
        }
    }

    private static void ScanTemplates(string root, List<ContextIndexEntry> entries, List<string> warnings, string now)
    {
        var templateDir = Path.Combine(root, ".github", "ISSUE_TEMPLATE");
        if (Directory.Exists(templateDir))
        {
            foreach (var file in Directory.EnumerateFiles(templateDir, "*.yml"))
            {
                var rel = ToForwardSlash(Path.GetRelativePath(root, file));
                entries.Add(BuildEntry(root, rel, "template", 1, now));
            }
        }
        else
        {
            warnings.Add("Optional scan path not found: .github/ISSUE_TEMPLATE");
        }

        var prTemplate = Path.Combine(root, ".github", "pull_request_template.md");
        if (File.Exists(prTemplate))
        {
            entries.Add(BuildEntry(root, ".github/pull_request_template.md", "template", 1, now));
        }
        else
        {
            warnings.Add("Optional scan path not found: .github/pull_request_template.md");
        }
    }

    private static void ScanGeneratedReports(string root, List<ContextIndexEntry> entries, List<string> warnings, string now)
    {
        var reportsDir = Path.Combine(root, ".tmp", "flowos");
        if (!Directory.Exists(reportsDir))
        {
            warnings.Add("No generated reports found at .tmp/flowos — run flowos-github commands to generate state snapshots.");
            return;
        }

        foreach (var file in Directory.EnumerateFiles(reportsDir, "*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            if (!string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase))
                continue;

            var rel = ToForwardSlash(Path.GetRelativePath(root, file));
            entries.Add(BuildEntry(root, rel, "generated-report", 2, now));
        }
    }

    private static void ScanSourceModules(string root, List<ContextIndexEntry> entries, List<string> warnings, string now)
    {
        var modulesDir = Path.Combine(root, "src", "Modules");
        if (!Directory.Exists(modulesDir))
        {
            warnings.Add("Optional scan path not found: src/Modules");
            return;
        }

        foreach (var moduleDir in Directory.EnumerateDirectories(modulesDir))
        {
            var moduleName = Path.GetFileName(moduleDir);
            var rel = ToForwardSlash(Path.GetRelativePath(root, moduleDir));
            var id = ToId(rel);
            entries.Add(new ContextIndexEntry
            {
                Id = id,
                Kind = "source-module",
                Path = rel,
                Title = $"{moduleName} Module",
                Summary = $"Source code for the {moduleName} bounded context.",
                Topics = [moduleName.ToLowerInvariant(), "domain", "module", "bounded-context"],
                RelevantTo = ["architecture-review", "domain-design", "implementation-planning"],
                SourceOfTruthRank = 1,
                FlowosArea = InferArea(rel),
                LastIndexedUtc = now,
            });
        }
    }

    private static ContextIndexEntry BuildEntry(string root, string relativePath, string kind, int sourceRank, string now)
    {
        var fullPath = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var title = InferTitle(fullPath, relativePath);
        var topics = InferTopics(relativePath);
        var relevantTo = InferRelevantTo(relativePath, topics);
        var area = InferArea(relativePath);
        var (tenantImpact, securityImpact) = InferImpacts(relativePath, topics);

        return new ContextIndexEntry
        {
            Id = ToId(relativePath),
            Kind = kind,
            Path = relativePath,
            Title = title,
            Topics = topics,
            RelevantTo = relevantTo,
            SourceOfTruthRank = sourceRank,
            FlowosArea = area,
            TenantImpact = tenantImpact,
            SecurityImpact = securityImpact,
            LastIndexedUtc = now,
        };
    }

    private static string InferTitle(string fullPath, string relativePath)
    {
        if (string.Equals(Path.GetExtension(fullPath), ".md", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(fullPath))
        {
            foreach (var line in File.ReadLines(fullPath))
            {
                var trimmed = line.TrimStart();
                if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                    return trimmed[2..].Trim();
            }
        }

        return Path.GetFileNameWithoutExtension(relativePath)
            .Replace('-', ' ')
            .Replace('_', ' ');
    }

    private static string[] InferTopics(string path)
    {
        var topics = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var segments = path.ToLowerInvariant().Split('/');
        foreach (var segment in segments)
        {
            var name = Path.GetFileNameWithoutExtension(segment);
            foreach (var part in name.Split(['-', '_']))
            {
                if (part.Length > 2)
                    topics.Add(part);
            }
        }

        return topics.OrderBy(t => t).ToArray();
    }

    private static string[] InferRelevantTo(string path, string[] topics)
    {
        var rel = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lower = path.ToLowerInvariant();

        if (ContainsAny(lower, "architecture", "module-boundary", "ddd", "aggregate"))
            rel.Add("architecture-review");

        if (ContainsAny(lower, "domain", "aggregate", "value-object", "bounded-context") ||
            ContainsAny(topics, "domain", "aggregate", "bounded"))
            rel.Add("domain-design");

        if (ContainsAny(lower, "issue", "template", "issue-type", "traceability", "planning", "backlog"))
            rel.Add("issue-planning");

        if (ContainsAny(lower, "pr", "pull-request", "pull_request", "review", "quality", "definition-of-done", "done"))
            rel.Add("pr-review");

        if (ContainsAny(lower, "test", "testing", "coverage", "xunit"))
            rel.Add("testing-governance");

        if (ContainsAny(lower, "label", "milestone", "relation", "backlog", "project", "governance", "drift", "taxonomy"))
            rel.Add("github-governance");

        if (ContainsAny(lower, "workflow", "developer", "delivery", "lifecycle", "planning", "implementation"))
            rel.Add("implementation-planning");

        if (ContainsAny(lower, "context", "routing", "ai-assisted", "codex", "skill"))
            rel.Add("context-routing");

        if (rel.Count == 0)
            rel.Add("implementation-planning");

        return rel.OrderBy(r => r).ToArray();
    }

    private static string InferArea(string path)
    {
        var lower = path.ToLowerInvariant();
        if (lower.Contains("booking")) return "booking";
        if (lower.Contains("membership")) return "membership";
        if (lower.Contains("payment")) return "payments";
        if (lower.Contains("auth")) return "auth";
        if (lower.Contains("test")) return "testing";
        if (lower.Contains("github") || lower.Contains("governance") || lower.Contains("taxonomy") ||
            lower.Contains("scripts/github") || lower.Contains(".github"))
            return "github-automation";
        return "platform";
    }

    private static (bool tenant, bool security) InferImpacts(string path, string[] topics)
    {
        var lower = path.ToLowerInvariant();
        var tenant = ContainsAny(lower, "tenant", "multi-tenant") || ContainsAny(topics, "tenant");
        var security = ContainsAny(lower, "auth", "secret", "token", "security", "permission") ||
                       ContainsAny(topics, "auth", "secret", "security");
        return (tenant, security);
    }

    internal static string ToId(string relativePath)
    {
        return relativePath
            .ToLowerInvariant()
            .Replace('\\', '-')
            .Replace('/', '-')
            .Replace('.', '-')
            .Replace(' ', '-')
            .Trim('-');
    }

    private static string ToForwardSlash(string path) => path.Replace('\\', '/');

    private static bool ContainsAny(string value, params string[] candidates)
        => candidates.Any(c => value.Contains(c, StringComparison.OrdinalIgnoreCase));

    private static bool ContainsAny(string[] values, params string[] candidates)
        => values.Any(v => candidates.Any(c => v.Contains(c, StringComparison.OrdinalIgnoreCase)));
}
