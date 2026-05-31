using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class IssueNormalizeCommand
{
    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        if (!CommandHelper.TryGetInt(args, "--issue", out var issueNumber))
        {
            Console.Error.WriteLine("Missing --issue parameter.");
            return 1;
        }

        var owner = CommandHelper.GetOption(args, "--owner");
        var repo = CommandHelper.GetOption(args, "--repo");
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        if (owner is null || repo is null)
        {
            Console.Error.WriteLine("Missing --owner or --repo parameter.");
            return 1;
        }

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var issueResult = await issueService.GetIssueAsync(new GitHubRepositoryRef(owner, repo), issueNumber, CancellationToken.None).ConfigureAwait(false);
        if (issueResult.IsFailure)
        {
            Console.Error.WriteLine("Issue normalization failed: " + string.Join(';', issueResult.Errors));
            return 1;
        }

        Console.WriteLine(dryRun ? "Dry run: no changes applied." : "Normalization complete.");
        Console.WriteLine($"Issue title: {issueResult.Value!.Title}");
        return 0;
    }
}
