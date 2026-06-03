using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Called by the pr-merged workflow after a PR is merged. Sets Status = Done on the PR
/// and closing issues so the board reflects the closed state without manual intervention.
/// Usage: flowos-github pr merged --pr &lt;N&gt; [--owner &lt;o&gt;] [--repo &lt;r&gt;]
/// </summary>
internal static class PullRequestMergedCommand
{
    private const string DoneStatus = "Done";
    private const string StatusFieldName = "Status";

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--pr", out var prNumber))
        {
            Console.Error.WriteLine("Missing --pr parameter.");
            return 1;
        }

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);

        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo. Pass them as flags or set repository.owner/name in flowos-github.config.json.");
            return 1;
        }

        var pullRequestService = provider.GetRequiredService<IGitHubPullRequestService>();
        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var projectService = provider.GetRequiredService<IGitHubProjectService>();
        var repository = new GitHubRepositoryRef(owner, repo);

        var prResult = await pullRequestService.GetPullRequestAsync(repository, prNumber, CancellationToken.None).ConfigureAwait(false);
        if (prResult.IsFailure)
        {
            Console.Error.WriteLine("Could not fetch PR: " + string.Join(';', prResult.Errors));
            return 1;
        }

        var pr = prResult.Value!;

        if (!pr.ProjectItems.Any() && !pr.ClosingIssues.Any())
        {
            Console.WriteLine($"PR #{prNumber} has no project items or closing issues — nothing to update.");
            return 0;
        }

        var hasFailure = false;
        foreach (var item in pr.ProjectItems)
        {
            var result = await projectService.SetProjectFieldValueAsync(item.ItemId, StatusFieldName, DoneStatus, CancellationToken.None).ConfigureAwait(false);
            if (result.IsSuccess)
                Console.WriteLine($"Status set to 'Done' in '{item.ProjectTitle}' for PR #{prNumber}.");
            else
            {
                Console.Error.WriteLine($"Could not set Status in '{item.ProjectTitle}' for PR #{prNumber}: {string.Join("; ", result.Errors)}. Set it manually.");
                hasFailure = true;
            }
        }

        foreach (var closingIssue in pr.ClosingIssues)
        {
            var issueResult = await issueService.GetIssueAsync(closingIssue.Repository, closingIssue.Number, CancellationToken.None).ConfigureAwait(false);
            if (issueResult.IsFailure)
            {
                Console.Error.WriteLine($"Could not fetch closing issue #{closingIssue.Number}: {string.Join("; ", issueResult.Errors)}. Set it manually.");
                hasFailure = true;
                continue;
            }

            foreach (var item in issueResult.Value!.ProjectItems)
            {
                var result = await projectService.SetProjectFieldValueAsync(item.ItemId, StatusFieldName, DoneStatus, CancellationToken.None).ConfigureAwait(false);
                if (result.IsSuccess)
                    Console.WriteLine($"Status set to 'Done' in '{item.ProjectTitle}' for issue #{closingIssue.Number}.");
                else
                {
                    Console.Error.WriteLine($"Could not set Status in '{item.ProjectTitle}' for issue #{closingIssue.Number}: {string.Join("; ", result.Errors)}. Set it manually.");
                    hasFailure = true;
                }
            }
        }

        return hasFailure ? 1 : 0;
    }
}
