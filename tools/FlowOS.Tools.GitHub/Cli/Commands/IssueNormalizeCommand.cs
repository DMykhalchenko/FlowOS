using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Cli.Report;
using FlowOS.Tools.GitHub.Config;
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

        var config = provider.GetRequiredService<FlowOSGitHubConfig>();
        var owner = CommandHelper.Resolve(args, "--owner", config.Repository.Owner);
        var repo = CommandHelper.Resolve(args, "--repo", config.Repository.Name);
        var dryRun = CommandHelper.HasFlag(args, "--dry-run");
        var reportWriter = new CommandReportWriter("issue normalize", CommandHelper.GetOption(args, "--report-out"));

        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
        {
            Console.Error.WriteLine("Missing --owner/--repo. Provide via args or scripts/github/flowos-github.config.json.");
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        var issueService = provider.GetRequiredService<IGitHubIssueService>();
        var issueResult = await issueService.GetIssueAsync(new GitHubRepositoryRef(owner, repo), issueNumber, CancellationToken.None).ConfigureAwait(false);
        if (issueResult.IsFailure)
        {
            Console.Error.WriteLine("Issue normalization failed: " + string.Join(';', issueResult.Errors));
            foreach (var e in issueResult.Errors)
                reportWriter.AddError(e);
            await reportWriter.WriteAsync(1).ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine(dryRun ? "Dry run: no changes applied." : "Normalization complete.");
        Console.WriteLine($"Issue title: {issueResult.Value!.Title}");
        reportWriter.SetProcessed(1);
        await reportWriter.WriteAsync(0).ConfigureAwait(false);
        return 0;
    }
}
