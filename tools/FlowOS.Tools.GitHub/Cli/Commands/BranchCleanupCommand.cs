using FlowOS.Tools.GitHub.Branch;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Lists and deletes remote branches whose PR has been merged into main.
/// Usage: flowos-github branch cleanup [--older-than &lt;days&gt;] [--confirm] [--dry-run]
/// Dry-run (default): prints the list without deleting.
/// --confirm: deletes all found branches (RequiresConfirm per mutation safety rules).
/// </summary>
internal static class BranchCleanupCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Pass them as flags or set repository.owner/name in flowos-github.config.json.");
            return 1;
        }

        int? olderThanDays = CommandHelper.GetOption(args, "--older-than") is { } s && int.TryParse(s, out var d) ? d : null;
        var confirm = CommandHelper.HasFlag(args, "--confirm");
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");

        var operation = provider.GetRequiredService<BranchCleanupOperation>();
        var result = await operation.ExecuteAsync(
            new BranchCleanupParams(new GitHubRepositoryRef(owner, repo), olderThanDays, confirm, dryRun),
            CancellationToken.None).ConfigureAwait(false);

        if (result.IsFailure)
        {
            Console.Error.WriteLine("branch cleanup failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        return result.Value!.Failed.Count > 0 ? 1 : 0;
    }
}
