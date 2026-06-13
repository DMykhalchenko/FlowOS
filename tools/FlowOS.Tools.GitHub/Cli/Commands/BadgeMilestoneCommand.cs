using System.Text.Json;
using FlowOS.Tools.GitHub.Badge;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class BadgeMilestoneCommand
{
    private static readonly TimeSpan StalenessThreshold = TimeSpan.FromHours(48);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static int Execute(string[] args)
    {
        var statePath = CommandHelper.GetOption(args, "--state-path")
                     ?? Path.Combine(Directory.GetCurrentDirectory(), ".tmp", "flowos", "state", "github-state.json");

        Console.WriteLine(BadgeOperation.Serialize(BuildBadge(statePath)));
        return 0;
    }

    internal static ShieldsBadgeDto BuildBadge(string statePath)
    {
        if (!File.Exists(statePath))
            return BadgeOperation.FallbackBadge();

        string json;
        try { json = File.ReadAllText(statePath); }
        catch { return BadgeOperation.FallbackBadge(); }

        FlowOSGitHubStateSnapshot snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<FlowOSGitHubStateSnapshot>(json, JsonOptions)
                    ?? throw new InvalidOperationException("null snapshot");
        }
        catch { return BadgeOperation.FallbackBadge(); }

        if (DateTimeOffset.TryParse(snapshot.ExportedAt, out var exportedAt)
            && DateTimeOffset.UtcNow - exportedAt > StalenessThreshold)
            return BadgeOperation.FallbackBadge();

        var activeMilestone = snapshot.Milestones
            .Where(m => string.Equals(m.State, "open", StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.Title, StringComparer.Ordinal)
            .FirstOrDefault();

        if (activeMilestone is null)
            return BadgeOperation.FallbackBadge();

        var milestoneIssues = snapshot.Issues
            .Where(i => string.Equals(i.Milestone, activeMilestone.Title, StringComparison.Ordinal))
            .ToList();

        var total = milestoneIssues.Count;
        var closed = milestoneIssues.Count(
            i => string.Equals(i.State, "closed", StringComparison.OrdinalIgnoreCase));

        return BadgeOperation.MilestoneBadge(activeMilestone.Title, closed, total);
    }
}
