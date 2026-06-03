using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class BacklogSyncCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();

        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var project = CommandHelper.Resolve(args, "--project", config.Project.Title) ?? "FlowOS Roadmap";
        var projectNodeId = CommandHelper.GetOption(args, "--project-node-id") ?? config.Project.NodeId;
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var includeClosed = CommandHelper.HasFlag(args, "--include-closed");

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        var repository = new GitHubRepositoryRef(owner, repo);
        var operation = provider.GetRequiredService<BulkSyncOperation>();

        var result = await operation.ExecuteAsync(
            new BulkSyncCommand(repository, project, projectNodeId, dryRun, includeClosed),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Bulk sync failed: " + string.Join(';', result.Errors));
            return 1;
        }

        var report = result.Value!;
        var mode = report.DryRun ? " (dry-run)" : string.Empty;

        Console.WriteLine($"Backlog sync complete{mode}: {report.Total} issues scanned.");
        Console.WriteLine($"  Changed:   {report.Changed}");
        Console.WriteLine($"  Unchanged: {report.Unchanged}");
        Console.WriteLine($"  Failed:    {report.Failed}");

        if (report.Errors.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine("Errors:");
            foreach (var (issueNumber, error) in report.Errors)
                Console.WriteLine($"  #{issueNumber}: {error}");
        }

        return report.Failed > 0 ? 2 : 0;
    }
}
