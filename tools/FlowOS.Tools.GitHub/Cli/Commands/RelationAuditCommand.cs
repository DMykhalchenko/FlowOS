using System.IO;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class RelationAuditCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var mapPath = CommandHelper.GetOption(args, "--map");
        var outputPath = CommandHelper.GetOption(args, "--out");

        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo) || mapPath is null || outputPath is null)
        {
            Console.Error.WriteLine("Missing required parameter(s): --owner/--repo (or config defaults), --map, --out");
            return 1;
        }

        if (!File.Exists(mapPath))
        {
            Console.Error.WriteLine($"Map file not found: {mapPath}");
            return 1;
        }

        var backlogMap = JsonSerializer.Deserialize<Dictionary<int, int>>(await File.ReadAllTextAsync(mapPath, CancellationToken.None).ConfigureAwait(false));
        if (backlogMap is null)
        {
            Console.Error.WriteLine("Failed to parse backlog map.");
            return 1;
        }

        var defaultRepository = new GitHubRepositoryRef(owner, repo);
        var relationService = provider.GetRequiredService<IGitHubRelationService>();
        var result = await relationService.AuditRelationsAsync(backlogMap, defaultRepository, GitHubRelationMode.AuditOnly, CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure)
        {
            Console.Error.WriteLine("Relation audit failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var report = result.Value!;
        await File.WriteAllTextAsync(outputPath, FormatReport(report), CancellationToken.None).ConfigureAwait(false);
        Console.WriteLine($"Wrote relation audit report to {outputPath}");
        return 0;
    }

    private static string FormatReport(FlowOSRelationAuditReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Backlog Relation Audit");
        if (report.CheckedRepository is not null)
        {
            builder.AppendLine($"Repository: {report.CheckedRepository.FullName}");
        }
        builder.AppendLine();

        foreach (var relation in report.Relations)
        {
            var childRepo = relation.ChildRepository?.FullName ?? report.CheckedRepository?.FullName ?? "unknown";
            var parentRepo = relation.ParentRepository?.FullName ?? report.CheckedRepository?.FullName ?? "unknown";
            builder.AppendLine($"- Child {childRepo}#{relation.ChildIssueNumber} -> Parent {parentRepo}#{relation.ParentIssueNumber} [{relation.Status}/{relation.EvidenceSource}]");
        }

        if (report.Warnings.Any())
        {
            builder.AppendLine();
            builder.AppendLine("## Warnings");
            foreach (var warning in report.Warnings)
            {
                builder.AppendLine($"- {warning}");
            }
        }

        if (report.IssuesRequiringManualReview.Any())
        {
            builder.AppendLine();
            builder.AppendLine("## Manual Review Required");
            foreach (var item in report.IssuesRequiringManualReview)
            {
                builder.AppendLine($"- {item}");
            }
        }

        return builder.ToString();
    }
}
