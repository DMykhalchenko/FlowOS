using System.Text.Json;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IterationNextCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly HashSet<string> SkipStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "In Progress", "Done", "Blocked", "Cancelled",
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var milestone    = CommandHelper.Resolve(args, "--milestone", null);
        var snapshotPath = CommandHelper.Resolve(args, "--snapshot", config.Paths.StateOutput);
        var jsonMode     = CommandHelper.HasFlag(args, "--json");

        // Resolve manifest path from milestone slug or default iteration dir.
        IterationManifest? manifest = null;
        if (milestone is not null)
        {
            var slug = milestone.ToLowerInvariant().Replace(" ", "-").Replace("/", "-");
            var manifestPath = Path.Combine(config.Paths.OutputRoot, "iterations", $"{slug}.json");
            manifest = TryLoadManifest(manifestPath);
        }
        else
        {
            // Try to find the most recently written manifest.
            var iterationsDir = Path.Combine(config.Paths.OutputRoot, "iterations");
            if (Directory.Exists(iterationsDir))
            {
                var latest = Directory.EnumerateFiles(iterationsDir, "*.json")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                if (latest is not null)
                    manifest = TryLoadManifest(latest);
            }
        }

        if (manifest is null)
        {
            return await FallbackToCandidatesAsync(provider, snapshotPath, jsonMode).ConfigureAwait(false);
        }

        // Load snapshot to get project status fields.
        if (snapshotPath is null || !File.Exists(snapshotPath))
        {
            Console.Error.WriteLine($"Snapshot file not found: {snapshotPath ?? "(none)"}. Run 'flowos-github state export' first.");
            return 1;
        }

        FlowOSGitHubStateSnapshot snapshot;
        try
        {
            var json = await File.ReadAllTextAsync(snapshotPath).ConfigureAwait(false);
            snapshot = JsonSerializer.Deserialize<FlowOSGitHubStateSnapshot>(json, JsonOptions)
                ?? throw new InvalidOperationException("Snapshot deserialized to null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read snapshot: {ex.Message}");
            return 1;
        }

        var projectStatusByIssue = snapshot.ProjectItems
            .Where(p => p.IssueNumber > 0)
            .ToDictionary(
                p => p.IssueNumber,
                p =>
                {
                    var statusField = p.Fields.FirstOrDefault(f =>
                        string.Equals(f.Name, "Status", StringComparison.OrdinalIgnoreCase));
                    return statusField?.Value;
                });

        var priorityOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["priority:p0"] = 0,
            ["priority:p1"] = 1,
            ["priority:p2"] = 2,
            ["priority:p3"] = 3,
        };

        var issuesByNumber = snapshot.Issues.ToDictionary(i => i.Number);

        var remaining = manifest.Issues
            .Where(n =>
            {
                projectStatusByIssue.TryGetValue(n, out var status);
                return status is null || !SkipStatuses.Contains(status);
            })
            .Select(n =>
            {
                issuesByNumber.TryGetValue(n, out var issue);
                var priorityLabel = issue?.Labels
                    .FirstOrDefault(l => l.StartsWith("priority:", StringComparison.OrdinalIgnoreCase));
                var priority = priorityLabel is not null && priorityOrder.TryGetValue(priorityLabel, out var p) ? p : 3;
                return (Number: n, Issue: issue, Priority: priority);
            })
            .OrderBy(x => x.Priority)
            .ThenBy(x => x.Number)
            .ToList();

        if (remaining.Count == 0)
        {
            if (jsonMode)
                Console.WriteLine("{}");
            else
                Console.WriteLine($"Iteration '{manifest.Milestone}' exhausted. Run `flowos-github iteration create --confirm` to plan the next one.");
            return 0;
        }

        var next = remaining[0];
        var sizeLabel = next.Issue?.Labels
            .FirstOrDefault(l => l.StartsWith("size:", StringComparison.OrdinalIgnoreCase));
        var sizeStr = sizeLabel is not null ? sizeLabel["size:".Length..] : "?";
        var repo = snapshot.Repository;
        var owner = snapshot.Owner;
        var url = $"https://github.com/{owner}/{repo}/issues/{next.Number}";

        if (jsonMode)
        {
            var output = new
            {
                number   = next.Number,
                title    = next.Issue?.Title ?? string.Empty,
                priority = next.Priority,
                size     = sizeStr,
                url,
            };
            Console.WriteLine(JsonSerializer.Serialize(output, JsonOptions));
        }
        else
        {
            Console.WriteLine($"Next: #{next.Number} [P{next.Priority}] ({sizeStr}) — {next.Issue?.Title ?? "(unknown)"}");
            Console.WriteLine($"  {url}");
            Console.WriteLine();
            Console.WriteLine($"  Run: flowos-github work start --issue {next.Number}");
        }

        return 0;
    }

    private static async Task<int> FallbackToCandidatesAsync(IServiceProvider provider, string? snapshotPath, bool jsonMode)
    {
        Console.WriteLine("No iteration manifest found. Falling back to iteration candidates.");

        if (snapshotPath is null || !File.Exists(snapshotPath))
        {
            Console.Error.WriteLine($"Snapshot file not found: {snapshotPath ?? "(none)"}. Run 'flowos-github state export' first.");
            return 1;
        }

        FlowOSGitHubStateSnapshot snapshot;
        try
        {
            var json = await File.ReadAllTextAsync(snapshotPath).ConfigureAwait(false);
            snapshot = JsonSerializer.Deserialize<FlowOSGitHubStateSnapshot>(json, JsonOptions)
                ?? throw new InvalidOperationException("Snapshot deserialized to null.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to read snapshot: {ex.Message}");
            return 1;
        }

        var candidateOp = provider.GetRequiredService<EvaluateIterationCandidatesOperation>();
        var result = candidateOp.Execute(new EvaluateIterationCandidatesCommand(snapshot));
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Candidate evaluation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var candidates = result.Value!;
        if (candidates.Count == 0)
        {
            if (jsonMode)
                Console.WriteLine("{}");
            else
                Console.WriteLine("No candidates available. Run `flowos-github iteration create --confirm` to plan the next iteration.");
            return 0;
        }

        var top = candidates[0];
        var url = $"https://github.com/{snapshot.Owner}/{snapshot.Repository}/issues/{top.IssueNumber}";

        if (jsonMode)
        {
            var sizeMark = top.SizeMissing ? "?" : top.SizePoints.ToString();
            var output = new
            {
                number   = top.IssueNumber,
                title    = top.Title,
                priority = top.Priority,
                size     = sizeMark,
                url,
            };
            Console.WriteLine(JsonSerializer.Serialize(output, JsonOptions));
        }
        else
        {
            var sizeMark = top.SizeMissing ? "?" : top.SizePoints.ToString();
            Console.WriteLine($"Next: #{top.IssueNumber} [P{top.Priority}] ({sizeMark}pt) — {top.Title}");
            Console.WriteLine($"  {url}");
            Console.WriteLine();
            Console.WriteLine($"  Run: flowos-github work start --issue {top.IssueNumber}");
        }

        return 0;
    }

    private static IterationManifest? TryLoadManifest(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<IterationManifest>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }
}
